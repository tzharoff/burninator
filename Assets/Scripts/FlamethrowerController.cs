using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The prototype's primary mechanic. Detection is a plain overlap-sphere + cone test with a
/// line-of-sight raycast that deliberately IGNORES other burnables, so a single sweep can cook
/// a whole cluster of eggs. That cluster payoff is the core thing this prototype is testing.
/// </summary>
public class FlamethrowerController : MonoBehaviour
{
    [Header("Flame Shape")]
    [Tooltip("How far the flame reaches, in metres.")]
    public float flameRange = 6f;

    [Tooltip("Half-angle of the damage cone, in degrees. 25 is a broad sweep; 12 is a precise lance.")]
    public float coneAngle = 25f;

    [Header("Flame Damage")]
    [Tooltip("Damage per second applied to anything inside the cone.")]
    public float flameDamagePerSecond = 40f;

    [Tooltip("Damage multiplier at the very edge of the cone (1 = no falloff).")]
    [Range(0.1f, 1f)] public float edgeDamageMultiplier = 0.6f;

    [Tooltip("Damage multiplier at maximum range (1 = no falloff).")]
    [Range(0.1f, 1f)] public float maxRangeDamageMultiplier = 0.7f;

    [Header("Fuel")]
    [Tooltip("Size of the fuel tank.")]
    public float fuelCapacity = 100f;

    [Tooltip("Fuel burned per second of firing. Capacity / this = seconds of continuous fire.")]
    public float fuelPerSecond = 12f;

    [Tooltip("Seconds spent standing in the refill station to go from empty to full.")]
    public float refillDuration = 2f;

    [Header("Feel")]
    [Tooltip("Sustained camera shake while firing (0..1).")]
    [Range(0f, 1f)] public float fireRumble = 0.45f;

    [Tooltip("Camera punch when a target ignites (0..1).")]
    [Range(0f, 1f)] public float igniteKick = 0.35f;

    [Tooltip("How far the weapon model kicks back while firing, in metres.")]
    public float weaponRecoil = 0.045f;

    public float nozzleLightIntensity = 5.5f;
    public float nozzleLightRange = 9f;

    [Header("Debug")]
    [Tooltip("Draw the flame cone and last frame's targets in the Scene view.")]
    public bool drawDebugGizmos = true;

    // --- wired up by ArenaBootstrap ---
    [HideInInspector] public Transform nozzle;
    [HideInInspector] public Transform weaponRoot;
    [HideInInspector] public Transform playerRoot;
    [HideInInspector] public SimpleCameraShake shake;

    ParticleSystem flameJet;
    ParticleSystem impactSparks;
    Light nozzleLight;
    AudioSource loopSource;

    float fuel;
    bool firing;
    bool wasFiring;
    float dryClickCooldown;
    float sparkCooldown;
    Vector3 weaponBasePos;
    Quaternion weaponBaseRot;

    readonly List<Vector3> debugHits = new List<Vector3>();

    public float Fuel => fuel;
    public float FuelFraction => Mathf.Clamp01(fuel / Mathf.Max(0.01f, fuelCapacity));
    public bool IsFiring => firing;
    public bool IsEmpty => fuel <= 0.01f;
    public int TargetsHitLastFrame { get; private set; }
    public float TotalFuelConsumed { get; private set; }

    // Note: ArenaBootstrap assigns tuning values right after AddComponent, i.e. after Awake
    // has already run, so everything derived from those values is initialised in Start.
    void Start()
    {
        if (nozzle == null) nozzle = transform;
        fuel = fuelCapacity;

        BuildEffects();
        if (weaponRoot != null)
        {
            weaponBasePos = weaponRoot.localPosition;
            weaponBaseRot = weaponRoot.localRotation;
        }
    }

    void BuildEffects()
    {
        flameJet = ProtoArt.MakeFlameJet(nozzle, flameRange, coneAngle);
        flameJet.transform.localPosition = Vector3.zero;
        flameJet.transform.localRotation = Quaternion.identity;

        // Parented to the debris root (not the nozzle) so sparks stay where they land in world space.
        impactSparks = ProtoArt.MakeBurst(null, new Color(1f, 0.85f, 0.4f), new Color(1f, 0.35f, 0.05f),
                                          0.10f, 3.2f, 0.5f, true);
        impactSparks.name = "FlameImpactSparks";

        var lgo = new GameObject("NozzleLight");
        lgo.transform.SetParent(nozzle, false);
        lgo.transform.localPosition = new Vector3(0f, 0f, 0.35f);
        nozzleLight = lgo.AddComponent<Light>();
        nozzleLight.type = LightType.Point;
        nozzleLight.color = new Color(1f, 0.6f, 0.22f);
        nozzleLight.range = nozzleLightRange;
        nozzleLight.intensity = 0f;
        nozzleLight.shadows = LightShadows.None;

        loopSource = gameObject.AddComponent<AudioSource>();
        loopSource.clip = ProtoAudio.FlameLoop;
        loopSource.loop = true;
        loopSource.playOnAwake = false;
        loopSource.spatialBlend = 0f;
        loopSource.volume = 0f;
        loopSource.Play();
    }

    void Update()
    {
        float dt = Time.deltaTime;
        dryClickCooldown -= dt;
        sparkCooldown -= dt;

        bool wantFire = Input.GetMouseButton(0)
                        && FirstPersonController.CursorLocked
                        && (GameManager.Instance == null || GameManager.Instance.AcceptsGameplayInput);

        if (wantFire && IsEmpty && Input.GetMouseButtonDown(0) && dryClickCooldown <= 0f)
        {
            ProtoAudio.Play2D(ProtoAudio.Sputter, 0.6f);
            dryClickCooldown = 0.35f;
        }

        firing = wantFire && !IsEmpty;

        if (firing)
        {
            float used = Mathf.Min(fuel, fuelPerSecond * dt);
            fuel -= used;
            TotalFuelConsumed += used;

            // The authority applies damage directly. A joined client instead reports where its
            // flame is pointing and lets the host run the same cone test.
            if (NetState.IsServer) DoFlameDamage(dt);

            if (shake != null) shake.SetRumble(fireRumble);

            if (fuel <= 0f && dryClickCooldown <= 0f)
            {
                ProtoAudio.Play2D(ProtoAudio.Sputter, 0.7f);
                dryClickCooldown = 0.35f;
            }
        }
        else
        {
            TargetsHitLastFrame = 0;
            debugHits.Clear();
        }

        // Report intent every frame while firing, plus once on release so the host stops cleanly.
        if (fireIntentSink != null && (firing || wasFiring))
            fireIntentSink(firing, nozzle.position, nozzle.forward);

        UpdateEffects(dt);
        wasFiring = firing;
    }

    /// <summary>
    /// Installed by the Net layer on a joined client's own flamethrower. Sends (firing, origin,
    /// direction) to the host, which runs <see cref="ApplyFlameCone"/> with the same numbers.
    /// </summary>
    [HideInInspector] public System.Action<bool, Vector3, Vector3> fireIntentSink;

    /// <summary>
    /// Server-side entry point for a remote player's flame. Uses this flamethrower's tuning so
    /// both players are cooking things at identical rates.
    /// </summary>
    public int ApplyRemoteFlame(Vector3 origin, Vector3 forward, Transform ignoreRoot, float dt)
    {
        return ApplyFlameCone(origin, forward, flameRange, coneAngle, flameDamagePerSecond,
                              edgeDamageMultiplier, maxRangeDamageMultiplier, ignoreRoot, dt, null);
    }

    void DoFlameDamage(float dt)
    {
        debugHits.Clear();

        bool emitSparks = sparkCooldown <= 0f;
        TargetsHitLastFrame = ApplyFlameCone(nozzle.position, nozzle.forward, flameRange, coneAngle,
                                             flameDamagePerSecond, edgeDamageMultiplier,
                                             maxRangeDamageMultiplier, playerRoot, dt,
                                             (aim, toNorm, ignited) =>
                                             {
                                                 debugHits.Add(aim);
                                                 if (ignited && shake != null) shake.Kick(igniteKick);
                                                 if (emitSparks && impactSparks != null)
                                                 {
                                                     impactSparks.transform.position = aim - toNorm * 0.35f;
                                                     impactSparks.Emit(4);
                                                 }
                                             });

        if (emitSparks) sparkCooldown = 0.045f;
    }

    // Shared scratch buffers. Static because ApplyFlameCone is called for every player on the
    // host, and there is never more than one call in flight at a time.
    static readonly Collider[] coneOverlapBuf = new Collider[128];
    static readonly RaycastHit[] coneRayBuf = new RaycastHit[16];
    static readonly HashSet<Burnable> coneHitSet = new HashSet<Burnable>();

    /// <summary>
    /// THE flame damage test, used for every player on the authority. Returns how many distinct
    /// targets were hit. The optional callback reports each hit for local cosmetic effects.
    ///
    /// Line of sight deliberately ignores other burnables so one sweep cooks a whole cluster.
    /// </summary>
    public static int ApplyFlameCone(Vector3 origin, Vector3 forward, float range, float coneAngleDeg,
                                     float damagePerSecond, float edgeMultiplier, float rangeMultiplier,
                                     Transform ignoreRoot, float dt,
                                     System.Action<Vector3, Vector3, bool> onHit)
    {
        coneHitSet.Clear();

        int count = Physics.OverlapSphereNonAlloc(origin, range, coneOverlapBuf, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var col = coneOverlapBuf[i];
            if (col == null) continue;

            var b = col.GetComponentInParent<Burnable>();
            if (b == null || b.IsDead || coneHitSet.Contains(b)) continue;

            Vector3 aim = b.AimPoint;
            Vector3 to = aim - origin;
            float dist = to.magnitude;
            if (dist > range || dist < 0.0001f) continue;

            float ang = Vector3.Angle(forward, to);
            if (ang > coneAngleDeg) continue;

            if (!ConeLineOfSight(origin, aim, ignoreRoot)) continue;

            coneHitSet.Add(b);

            float angT = Mathf.Clamp01(ang / Mathf.Max(0.01f, coneAngleDeg));
            float distT = Mathf.Clamp01(dist / Mathf.Max(0.01f, range));
            float mult = Mathf.Lerp(1f, edgeMultiplier, angT * angT)
                       * Mathf.Lerp(1f, rangeMultiplier, distT);

            bool wasBurning = b.IsBurning;
            b.ApplyFlame(damagePerSecond * mult, dt);

            onHit?.Invoke(aim, to / dist, !wasBurning && b.IsBurning);
        }

        return coneHitSet.Count;
    }

    /// <summary>
    /// Only world geometry blocks the flame. Other burnables (and player bodies) are transparent
    /// to the check so a sweep across a cluster reaches every egg in it.
    /// </summary>
    static bool ConeLineOfSight(Vector3 origin, Vector3 target, Transform ignoreRoot)
    {
        Vector3 dir = target - origin;
        float dist = dir.magnitude;
        if (dist < 0.05f) return true;
        dir /= dist;

        int n = Physics.RaycastNonAlloc(origin, dir, coneRayBuf, dist - 0.05f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = coneRayBuf[i].collider;
            if (c == null) continue;
            if (c.GetComponentInParent<Burnable>() != null) continue;              // burnables never block
            if (c.GetComponentInParent<PlayerHealth>() != null) continue;          // no blocking your buddy
            if (ignoreRoot != null && c.transform.IsChildOf(ignoreRoot)) continue; // own body never blocks
            return false;
        }
        return true;
    }

    void UpdateEffects(float dt)
    {
        if (flameJet != null)
        {
            var em = flameJet.emission;
            em.enabled = firing;
            if (firing && !flameJet.isPlaying) flameJet.Play();
            if (!firing && flameJet.isPlaying) flameJet.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        if (nozzleLight != null)
        {
            float target = firing ? nozzleLightIntensity * Random.Range(0.78f, 1.22f) : 0f;
            nozzleLight.intensity = Mathf.Lerp(nozzleLight.intensity, target, 1f - Mathf.Exp(-25f * dt));
        }

        if (loopSource != null)
        {
            loopSource.volume = Mathf.Lerp(loopSource.volume, firing ? 0.5f : 0f, 1f - Mathf.Exp(-14f * dt));
            loopSource.pitch = firing ? Random.Range(0.97f, 1.03f) : 1f;
        }

        if (firing && !wasFiring)
            ProtoAudio.Play2D(ProtoAudio.Ignite, 0.45f, Random.Range(1.15f, 1.3f));

        // Weapon model recoil / vibration.
        if (weaponRoot != null)
        {
            Vector3 targetPos = weaponBasePos;
            Quaternion targetRot = weaponBaseRot;
            if (firing)
            {
                float t = Time.time * 34f;
                targetPos += new Vector3(
                    (Mathf.PerlinNoise(t, 3f) * 2f - 1f) * weaponRecoil * 0.5f,
                    (Mathf.PerlinNoise(7f, t) * 2f - 1f) * weaponRecoil * 0.5f,
                    -weaponRecoil);
                targetRot *= Quaternion.Euler(-2.2f, 0f, (Mathf.PerlinNoise(t, t) * 2f - 1f) * 2f);
            }
            weaponRoot.localPosition = Vector3.Lerp(weaponRoot.localPosition, targetPos, 1f - Mathf.Exp(-22f * dt));
            weaponRoot.localRotation = Quaternion.Slerp(weaponRoot.localRotation, targetRot, 1f - Mathf.Exp(-18f * dt));
        }
    }

    /// <summary>
    /// Spend fuel on something other than flame (currently grenades). Returns false and spends
    /// nothing if the tank is short, so the caller can play a failure cue.
    /// </summary>
    public bool TryConsumeFuel(float amount)
    {
        if (amount <= 0f) return true;
        if (fuel < amount) return false;
        fuel -= amount;
        TotalFuelConsumed += amount;
        return true;
    }

    /// <summary>Called by the fuel station. Returns true when the tank is full.</summary>
    public bool RefillTick(float dt)
    {
        if (fuel >= fuelCapacity) return true;
        fuel = Mathf.Min(fuelCapacity, fuel + (fuelCapacity / Mathf.Max(0.05f, refillDuration)) * dt);
        return fuel >= fuelCapacity;
    }

    public void FillInstantly() => fuel = fuelCapacity;

    void OnDrawGizmosSelected()
    {
        if (!drawDebugGizmos) return;
        Transform t = nozzle != null ? nozzle : transform;

        Gizmos.color = new Color(1f, 0.5f, 0.1f, 0.9f);
        Vector3 o = t.position;
        int segments = 24;
        for (int i = 0; i < segments; i++)
        {
            float a = (i / (float)segments) * Mathf.PI * 2f;
            Vector3 offset = (t.up * Mathf.Sin(a) + t.right * Mathf.Cos(a)) * Mathf.Tan(coneAngle * Mathf.Deg2Rad) * flameRange;
            Gizmos.DrawLine(o, o + t.forward * flameRange + offset);
        }
        Gizmos.color = new Color(1f, 0.2f, 0f, 1f);
        for (int i = 0; i < debugHits.Count; i++) Gizmos.DrawWireSphere(debugHits[i], 0.3f);
    }
}
