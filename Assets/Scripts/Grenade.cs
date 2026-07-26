using UnityEngine;

/// <summary>
/// Frag grenade. Deliberately bypasses the heat/ignition model - it is the panic button and the
/// cluster nuke, not another way to cook things slowly. Radial damage with distance falloff and a
/// line-of-sight check so cover actually matters.
///
/// Detonation is a static helper so the networked path can run the exact same blast on the server.
/// </summary>
public class Grenade : MonoBehaviour
{
    [Header("Fuse")]
    [Tooltip("Seconds from throw to detonation.")]
    public float fuseTime = 1.6f;

    [Tooltip("Beeps get faster as the fuse runs down. Beeps per second at throw time.")]
    public float beepHzStart = 3f;

    [Tooltip("Beeps per second just before detonation.")]
    public float beepHzEnd = 14f;

    [Header("Blast")]
    [Tooltip("Radius of the explosion in metres.")]
    public float blastRadius = 5f;

    [Tooltip("Damage at the centre of the blast. Egg health is 100, so a centred hit kills outright.")]
    public float blastDamage = 120f;

    [Tooltip("Fraction of blast damage still applied at the very edge of the radius.")]
    [Range(0f, 1f)] public float edgeDamageFraction = 0.25f;

    [Header("Friendly fire")]
    [Tooltip("Grenades hurt players too, including the thrower. This is what makes blast radius a real decision.")]
    public bool damagesPlayers = true;

    [Tooltip("Damage multiplier applied to players (as opposed to eggs and creatures).")]
    [Range(0f, 1f)] public float playerDamageMultiplier = 0.6f;

    [Header("Physics")]
    [Tooltip("How much velocity is kept when bouncing off geometry. 0 = dead thud, 0.6 = lively.")]
    [Range(0f, 0.9f)] public float bounciness = 0.35f;

    [Header("Feel")]
    [Tooltip("Camera shake radius. Players inside this get a kick scaled by distance.")]
    public float shakeRadius = 14f;

    Rigidbody rb;
    Material shellMat;
    Material bandMat;
    Light blinkLight;
    float fuse;
    float beepTimer;
    bool detonated;
    Vector3 lastVelocity;

    static readonly Collider[] blastBuf = new Collider[192];
    static readonly RaycastHit[] losBuf = new RaycastHit[16];

    void Awake()
    {
        rb = gameObject.AddComponent<Rigidbody>();
        rb.mass = 1.1f;
        rb.linearDamping = 0.12f;
        rb.angularDamping = 0.4f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        var col = gameObject.AddComponent<SphereCollider>();
        col.radius = 0.11f;

        BuildVisuals();
        fuse = fuseTime;
    }

    void BuildVisuals()
    {
        shellMat = ProtoArt.Lit(new Color(0.14f, 0.15f, 0.13f), 0.35f, 0.6f);
        bandMat = ProtoArt.Emissive(new Color(0.35f, 0.06f, 0.05f), new Color(2f, 0.15f, 0.1f), 0.5f);

        ProtoArt.Prim(PrimitiveType.Sphere, "Shell", transform, Vector3.zero,
                      new Vector3(0.2f, 0.2f, 0.2f), shellMat, false, false);
        ProtoArt.Prim(PrimitiveType.Cylinder, "Band", transform, Vector3.zero,
                      new Vector3(0.215f, 0.045f, 0.215f), bandMat, false, false);

        var lgo = new GameObject("BlinkLight");
        lgo.transform.SetParent(transform, false);
        blinkLight = lgo.AddComponent<Light>();
        blinkLight.type = LightType.Point;
        blinkLight.range = 4f;
        blinkLight.intensity = 0f;
        blinkLight.color = new Color(1f, 0.2f, 0.12f);
        blinkLight.shadows = LightShadows.None;
    }

    /// <summary>Throw it. Call immediately after instantiating.</summary>
    public void Launch(Vector3 velocity, Collider ignoreCollider)
    {
        if (rb == null) rb = GetComponent<Rigidbody>();
        rb.linearVelocity = velocity;
        rb.angularVelocity = Random.insideUnitSphere * 12f;
        lastVelocity = velocity;

        // Never bounce off the person who threw it.
        if (ignoreCollider != null)
        {
            var mine = GetComponent<Collider>();
            if (mine != null) Physics.IgnoreCollision(mine, ignoreCollider, true);
        }

        ProtoAudio.PlayAt(ProtoAudio.GrenadeThrow, transform.position, 0.5f, Random.Range(0.95f, 1.1f));
    }

    void FixedUpdate()
    {
        if (rb != null) lastVelocity = rb.linearVelocity;
    }

    void Update()
    {
        if (detonated) return;

        float dt = Time.deltaTime;
        fuse -= dt;

        float t = 1f - Mathf.Clamp01(fuse / Mathf.Max(0.01f, fuseTime));

        // Accelerating beep + blink so the fuse is readable without a UI element.
        float hz = Mathf.Lerp(beepHzStart, beepHzEnd, t * t);
        beepTimer -= dt;
        if (beepTimer <= 0f)
        {
            beepTimer = 1f / Mathf.Max(0.5f, hz);
            ProtoAudio.PlayAt(ProtoAudio.GrenadeBeep, transform.position, 0.35f, Mathf.Lerp(1f, 1.7f, t));
            if (blinkLight != null) blinkLight.intensity = 4.5f;
        }

        if (blinkLight != null)
            blinkLight.intensity = Mathf.Lerp(blinkLight.intensity, 0f, 1f - Mathf.Exp(-14f * dt));

        if (bandMat != null)
            ProtoArt.SetEmission(bandMat, new Color(2.2f, 0.15f, 0.1f) * (0.3f + 0.7f * Mathf.Clamp01(blinkLight.intensity / 4.5f)));

        // Only the authority decides when it goes off. Clients keep beeping and blinking until
        // the host tells them it detonated, which keeps the audio cue honest without duplicating
        // the damage.
        if (fuse <= 0f && NetState.IsServer) Detonate();
    }

    void OnCollisionEnter(Collision c)
    {
        if (detonated || rb == null || bounciness <= 0f) return;
        if (c.contactCount == 0) return;

        Vector3 n = c.GetContact(0).normal;
        if (lastVelocity.sqrMagnitude > 1f)
            rb.linearVelocity = Vector3.Reflect(lastVelocity, n) * bounciness;
    }

    /// <summary>Online the Net layer despawns through NGO instead of plain Destroy.</summary>
    [HideInInspector] public System.Action despawnHandler;

    public void Detonate()
    {
        if (detonated) return;
        detonated = true;

        Explode(transform.position, blastRadius, blastDamage, edgeDamageFraction,
                damagesPlayers, playerDamageMultiplier, shakeRadius);

        if (despawnHandler != null) despawnHandler();
        else Destroy(gameObject);
    }

    /// <summary>Client-side: show the blast without applying any damage.</summary>
    public void PlayRemoteDetonation()
    {
        if (detonated) return;
        detonated = true;
        SpawnBlastEffects(transform.position, blastRadius);
        ShakeNearbyCameras(transform.position, shakeRadius);
    }

    /// <summary>
    /// The actual blast. Static so the authoritative (server) path can call it directly without
    /// needing a live Grenade component.
    /// </summary>
    public static void Explode(Vector3 centre, float radius, float damage, float edgeFraction,
                               bool hitPlayers, float playerMultiplier, float shakeRadius)
    {
        SpawnBlastEffects(centre, radius);

        int count = Physics.OverlapSphereNonAlloc(centre, radius, blastBuf, ~0, QueryTriggerInteraction.Ignore);

        // A single collider can belong to a target with several colliders; only damage each once.
        var seenBurnables = new System.Collections.Generic.HashSet<Burnable>();
        var seenPlayers = new System.Collections.Generic.HashSet<PlayerHealth>();

        for (int i = 0; i < count; i++)
        {
            var col = blastBuf[i];
            if (col == null) continue;

            var burnable = col.GetComponentInParent<Burnable>();
            var player = burnable == null ? col.GetComponentInParent<PlayerHealth>() : null;
            if (burnable == null && player == null) continue;

            Vector3 point = burnable != null ? burnable.AimPoint
                                             : player.transform.position + Vector3.up * 1.0f;

            float dist = Vector3.Distance(centre, point);
            if (dist > radius) continue;
            if (!BlastReaches(centre, point)) continue;

            float falloff = Mathf.Lerp(1f, edgeFraction, Mathf.Clamp01(dist / Mathf.Max(0.01f, radius)));

            if (burnable != null)
            {
                if (burnable.IsDead || !seenBurnables.Add(burnable)) continue;
                burnable.ApplyDamage(damage * falloff);
            }
            else
            {
                if (!hitPlayers || player.IsDead || !seenPlayers.Add(player)) continue;
                player.TakeDamage(damage * falloff * playerMultiplier, centre);
            }
        }

        ShakeNearbyCameras(centre, shakeRadius);
    }

    /// <summary>Camera kick for anyone nearby, thrower included.</summary>
    static void ShakeNearbyCameras(Vector3 centre, float shakeRadius)
    {
        var shakes = Object.FindObjectsByType<SimpleCameraShake>(FindObjectsSortMode.None);
        for (int i = 0; i < shakes.Length; i++)
        {
            float d = Vector3.Distance(centre, shakes[i].transform.position);
            if (d > shakeRadius) continue;
            shakes[i].Kick(Mathf.Lerp(0.9f, 0.12f, d / Mathf.Max(0.01f, shakeRadius)));
        }
    }

    /// <summary>Only world geometry blocks a blast. Consistent with the flamethrower's LOS rule.</summary>
    static bool BlastReaches(Vector3 from, Vector3 to)
    {
        Vector3 dir = to - from;
        float dist = dir.magnitude;
        if (dist < 0.1f) return true;
        dir /= dist;

        int n = Physics.RaycastNonAlloc(from, dir, losBuf, dist - 0.1f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = losBuf[i].collider;
            if (c == null) continue;
            if (c.GetComponentInParent<Burnable>() != null) continue;
            if (c.GetComponentInParent<PlayerHealth>() != null) continue;
            if (c.GetComponent<Grenade>() != null) continue;
            return false;
        }
        return true;
    }

    static void SpawnBlastEffects(Vector3 centre, float radius)
    {
        ProtoAudio.PlayAt(ProtoAudio.Explosion, centre, 1f, Random.Range(0.92f, 1.08f));

        var fire = ProtoArt.MakeBurst(ProtoArt.DetachedRoot, new Color(1f, 0.9f, 0.5f), new Color(1f, 0.32f, 0.04f),
                                      radius * 0.30f, radius * 3.2f, 0.7f, false);
        fire.transform.position = centre;
        fire.Emit(60);
        Object.Destroy(fire.gameObject, 2.5f);

        var debris = ProtoArt.MakeBurst(ProtoArt.DetachedRoot, new Color(0.35f, 0.32f, 0.3f), new Color(0.12f, 0.11f, 0.1f),
                                        radius * 0.10f, radius * 2.2f, 1.4f, true);
        debris.transform.position = centre;
        debris.Emit(45);
        Object.Destroy(debris.gameObject, 3f);

        var flashGo = new GameObject("BlastFlash");
        if (ProtoArt.DetachedRoot != null) flashGo.transform.SetParent(ProtoArt.DetachedRoot, false);
        flashGo.transform.position = centre;
        var flash = flashGo.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.range = radius * 4f;
        flash.intensity = 22f;
        flash.color = new Color(1f, 0.62f, 0.22f);
        flash.shadows = LightShadows.None;
        flashGo.AddComponent<BlastFlash>();
    }
}

/// <summary>Decays and removes the explosion flash light.</summary>
public class BlastFlash : MonoBehaviour
{
    Light l;
    void Awake() => l = GetComponent<Light>();

    void Update()
    {
        if (l == null) { Destroy(gameObject); return; }
        l.intensity -= Time.deltaTime * 55f;
        if (l.intensity <= 0f) Destroy(gameObject);
    }
}
