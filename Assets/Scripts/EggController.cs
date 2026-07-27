using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// An alien egg. Owns its incubation clock and all of the readability work: pulse, glow,
/// heat colour, char, and the world-space incubation bar.
///
/// States: Incubating -> (Heating) -> (Burning) -> Destroyed, or Incubating -> Hatched.
/// </summary>
public class EggController : Burnable
{
    public enum EggKind { Drone, Skitterer, Tank, Nurse }
    public enum EggState { Incubating, Heating, Burning, Destroyed, Hatched }

    [Header("Variant")]
    public EggKind kind = EggKind.Drone;

    [Header("Incubation")]
    [Tooltip("Seconds until this egg hatches. Set by the spawner at spawn time.")]
    public float incubationDuration = 18f;

    [Tooltip("Fraction of incubation at which the egg starts visibly panicking.")]
    [Range(0.3f, 0.95f)] public float alarmThreshold = 0.62f;

    [Tooltip("While the egg is on fire its incubation clock stops. Rewards committing to a target.")]
    public bool burningPausesIncubation = true;

    [Header("Look")]
    public Color idleColor = new Color(0.62f, 0.72f, 0.48f);
    public Color alarmColor = new Color(0.85f, 0.22f, 0.16f);
    public Color heatColor = new Color(1f, 0.45f, 0.06f);
    public Color charColor = new Color(0.09f, 0.08f, 0.075f);

    [Tooltip("Idle pulses per second at spawn.")]
    public float pulseHzCalm = 0.9f;

    [Tooltip("Pulses per second right before hatching.")]
    public float pulseHzPanic = 5.5f;

    public static readonly List<EggController> Active = new List<EggController>();

    public EggState State { get; private set; } = EggState.Incubating;
    public float Incubation01 => Mathf.Clamp01(incubationTimer / Mathf.Max(0.01f, incubationDuration));
    public float TimeToHatch => Mathf.Max(0f, incubationDuration - incubationTimer);
    public bool IsNurse => kind == EggKind.Nurse;

    float incubationTimer;
    float spawnAnimT;
    Vector3 baseScale;

    Transform body;
    Renderer bodyRend;
    Material bodyMat;
    Light glow;
    WorldBar bar;
    ParticleSystem fire;
    ParticleSystem popBurst;

    public override Vector3 AimPoint => body != null ? body.position : transform.position + Vector3.up * 0.45f;

    protected override void Awake()
    {
        base.Awake();
        BuildVisuals();
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        if (!Active.Contains(this)) Active.Add(this);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        Active.Remove(this);
    }

    void BuildVisuals()
    {
        bodyMat = ProtoArt.Emissive(idleColor, Color.black, 0.42f);

        var go = ProtoArt.Prim(PrimitiveType.Sphere, "EggBody", transform, new Vector3(0f, 0.46f, 0f),
                               new Vector3(0.62f, 0.82f, 0.62f), bodyMat);
        body = go.transform;
        bodyRend = go.GetComponent<Renderer>();
        baseScale = body.localScale;

        // Squat base so the egg reads as planted in the floor rather than floating.
        ProtoArt.Prim(PrimitiveType.Sphere, "EggBase", transform, new Vector3(0f, 0.08f, 0f),
                      new Vector3(0.7f, 0.16f, 0.7f), ProtoArt.Lit(new Color(0.16f, 0.19f, 0.14f)), false);

        var lgo = new GameObject("EggGlow");
        lgo.transform.SetParent(transform, false);
        lgo.transform.localPosition = new Vector3(0f, 0.5f, 0f);
        glow = lgo.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.range = 3.2f;
        glow.intensity = 0f;
        glow.color = alarmColor;
        glow.shadows = LightShadows.None;

        bar = WorldBar.Create(transform, new Vector3(0f, 1.12f, 0f), 0.8f, 0.1f);

        fire = ProtoArt.MakeBodyFire(transform, 0.4f);
        fire.transform.localPosition = new Vector3(0f, 0.45f, 0f);

        popBurst = ProtoArt.MakeBurst(transform, new Color(0.8f, 0.95f, 0.55f), new Color(0.3f, 0.4f, 0.15f),
                                      0.22f, 4.5f, 0.9f, true);
        popBurst.transform.localPosition = new Vector3(0f, 0.45f, 0f);
    }

    /// <summary>Called by the spawner right after Instantiate.</summary>
    public void Configure(float incubation, float hp, float igniteSeconds, float burnSeconds, float burnDps)
    {
        incubationDuration = incubation;
        maxHealth = hp;
        heatToIgnite = igniteSeconds;
        burnDuration = burnSeconds;
        burnDamagePerSecond = burnDps;
        health = maxHealth;
    }

    public void ConfigureVariant(EggKind newKind)
    {
        kind = newKind;

        switch (kind)
        {
            case EggKind.Skitterer:
                idleColor = new Color(0.78f, 0.16f, 0.10f);
                alarmColor = new Color(1f, 0.28f, 0.08f);
                baseScale = new Vector3(0.46f, 0.92f, 0.46f);
                pulseHzCalm = 1.8f;
                pulseHzPanic = 7.5f;
                gameObject.name = "Skitterer Egg";
                break;
            case EggKind.Tank:
                idleColor = new Color(0.12f, 0.34f, 0.72f);
                alarmColor = new Color(0.25f, 0.65f, 1f);
                baseScale = new Vector3(0.82f, 0.92f, 0.82f);
                pulseHzCalm = 0.55f;
                pulseHzPanic = 3.2f;
                gameObject.name = "Tank Egg";
                break;
            case EggKind.Nurse:
                idleColor = new Color(0.66f, 0.18f, 0.78f);
                alarmColor = new Color(1f, 0.25f, 0.78f);
                baseScale = new Vector3(0.72f, 1.08f, 0.72f);
                pulseHzCalm = 1.4f;
                pulseHzPanic = 6.5f;
                gameObject.name = "Nurse Egg";
                break;
            default:
                gameObject.name = "Drone Egg";
                break;
        }

        if (bodyMat != null) bodyMat.color = idleColor;
        if (glow != null) glow.color = alarmColor;
        if (body != null) body.localScale = baseScale;
    }

    protected override void BurnableUpdate(float dt)
    {
        if (State == EggState.Destroyed || State == EggState.Hatched) return;

        spawnAnimT = Mathf.Min(1f, spawnAnimT + dt * 2.5f);

        bool frozen = burningPausesIncubation && IsBurning;
        if (!frozen) incubationTimer += dt;

        // State bookkeeping (drives HUD readability more than logic).
        if (IsBurning) State = EggState.Burning;
        else if (Heat01 > 0.05f) State = EggState.Heating;
        else State = EggState.Incubating;

        UpdateLook(dt, frozen);

        // The clock runs on every machine so the visuals stay in step, but only the authority is
        // allowed to actually hatch. Clients find out when the host despawns the egg.
        if (incubationTimer >= incubationDuration && HasAuthority)
            Hatch();
    }

    /// <summary>
    /// Replicated burn state, pushed in by the Net layer on remote clients. Kept separate from the
    /// simulation fields so the server path is completely untouched.
    /// </summary>
    [HideInInspector] public bool netRemote;
    [HideInInspector] public float netHeat01;
    [HideInInspector] public float netHealth01;
    [HideInInspector] public bool netBurning;
    [HideInInspector] public bool netBeingFlamed;

    public override float Heat01 => netRemote ? Mathf.Clamp01(netHeat01) : base.Heat01;
    public override float Health01 => netRemote ? Mathf.Clamp01(netHealth01) : base.Health01;
    public override bool IsBurning => netRemote ? netBurning : base.IsBurning;
    public override bool IsBeingFlamed => netRemote ? netBeingFlamed : base.IsBeingFlamed;

    /// <summary>Client-side: play the destruction show without touching authoritative state.</summary>
    public void PlayRemoteDestruction()
    {
        if (State == EggState.Destroyed || State == EggState.Hatched) return;
        State = EggState.Destroyed;
        SpawnDestructionEffects();
    }

    /// <summary>Client-side: play the hatch show without spawning anything.</summary>
    public void PlayRemoteHatch()
    {
        if (State == EggState.Destroyed || State == EggState.Hatched) return;
        State = EggState.Hatched;
        SpawnHatchEffects();
    }

    void UpdateLook(float dt, bool frozen)
    {
        float inc = Incubation01;
        float heat = Heat01;

        // --- pulse: faster and deeper as hatching approaches ---
        float alarm = Mathf.InverseLerp(alarmThreshold, 1f, inc);
        float hz = Mathf.Lerp(pulseHzCalm, pulseHzPanic, alarm * alarm);
        float amp = Mathf.Lerp(0.035f, 0.16f, alarm);
        float pulse = Mathf.Sin(Time.time * hz * Mathf.PI * 2f);
        float squash = 1f + pulse * amp;

        // Pop-in animation on spawn.
        float spawnScale = Mathf.SmoothStep(0.05f, 1f, spawnAnimT);

        // Recoil away from the flame: shrink slightly while being cooked.
        float cook = IsBeingFlamed ? 0.94f : 1f;

        body.localScale = new Vector3(
            baseScale.x * (2f - squash) * spawnScale * cook,
            baseScale.y * squash * spawnScale,
            baseScale.z * (2f - squash) * spawnScale * cook);

        // Jitter when close to hatching, and hard shake while being flamed.
        float jitter = alarm * 0.035f + (IsBeingFlamed ? 0.03f : 0f);
        body.localPosition = new Vector3(
            Random.Range(-jitter, jitter),
            0.46f * spawnScale + Random.Range(-jitter, jitter) * 0.5f,
            Random.Range(-jitter, jitter));

        // --- colour: char as health drops, tint red as it panics ---
        float charT = IsBurning || heat > 0f ? 1f - Health01 : 0f;
        Color albedo = Color.Lerp(Color.Lerp(idleColor, alarmColor * 0.9f, alarm * 0.55f), charColor, charT);
        bodyMat.color = albedo;

        // --- emission: orange while heating, red pulse while alarmed, white-hot while burning ---
        Color emis = Color.black;
        if (alarm > 0f)
            emis += alarmColor * (alarm * (0.35f + 0.65f * Mathf.Abs(pulse))) * 1.4f;
        if (heat > 0f)
            emis += heatColor * Mathf.Pow(heat, 1.4f) * 3.2f;
        if (IsBurning)
            emis += new Color(1f, 0.55f, 0.12f) * (1.5f + 0.9f * Mathf.Sin(Time.time * 25f));
        ProtoArt.SetEmission(bodyMat, emis);

        glow.color = IsBurning || heat > 0.15f ? heatColor : alarmColor;
        float targetGlow = Mathf.Max(alarm * 1.6f * (0.4f + 0.6f * Mathf.Abs(pulse)), heat * 2.6f)
                         + (IsBurning ? 3.2f : 0f);
        glow.intensity = Mathf.Lerp(glow.intensity, targetGlow, 1f - Mathf.Exp(-12f * dt));

        // --- bar ---
        if (bar != null)
        {
            bar.SetValue(inc);
            Color c = inc < alarmThreshold
                ? Color.Lerp(new Color(0.5f, 0.85f, 0.35f), new Color(0.95f, 0.85f, 0.2f), inc / alarmThreshold)
                : Color.Lerp(new Color(0.95f, 0.85f, 0.2f), new Color(1f, 0.15f, 0.1f), alarm);
            if (frozen) c = new Color(0.35f, 0.75f, 1f); // clearly "you have stopped the clock"
            bar.SetColor(c);
        }
    }

    protected override void OnIgnite()
    {
        if (fire != null) fire.Play();
        ProtoAudio.PlayAt(ProtoAudio.Ignite, transform.position, 0.75f, Random.Range(0.85f, 1.0f));
        if (popBurst != null) popBurst.Emit(10);
    }

    protected override void OnBurnedOut()
    {
        if (fire != null) fire.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    protected override void OnFlameHit()
    {
        // Handled visually in UpdateLook via IsBeingFlamed.
    }

    void Hatch()
    {
        if (State == EggState.Hatched || State == EggState.Destroyed) return;
        State = EggState.Hatched;

        SpawnHatchEffects();

        if (GameManager.Instance != null)
            GameManager.Instance.NotifyEggHatched(transform.position + Vector3.up * 0.4f, kind);

        Active.Remove(this);
        DespawnOrDestroy();
    }

    void SpawnHatchEffects()
    {
        ProtoAudio.PlayAt(ProtoAudio.Hatch, transform.position, 1f, Random.Range(0.9f, 1.1f));
        if (popBurst != null)
        {
            popBurst.transform.SetParent(ProtoArt.DetachedRoot, true);
            popBurst.Emit(24);
            Destroy(popBurst.gameObject, 1.5f);
        }
        LeaveShell(new Color(0.30f, 0.34f, 0.24f));
    }

    protected override void OnDeath()
    {
        if (State == EggState.Destroyed) return;
        State = EggState.Destroyed;

        SpawnDestructionEffects();

        if (GameManager.Instance != null)
            GameManager.Instance.NotifyEggDestroyed();

        if (IsNurse && QueenEggController.Instance != null)
            QueenEggController.Instance.NotifyNurseDestroyed(this);

        Active.Remove(this);
        DespawnOrDestroy();
    }

    void SpawnDestructionEffects()
    {
        ProtoAudio.PlayAt(ProtoAudio.EggPop, transform.position, 0.85f, Random.Range(0.9f, 1.15f));

        if (popBurst != null)
        {
            popBurst.transform.SetParent(ProtoArt.DetachedRoot, true);
            var main = popBurst.main;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.6f, 0.15f), new Color(0.2f, 0.18f, 0.17f));
            popBurst.Emit(28);
            Destroy(popBurst.gameObject, 1.5f);
        }

        if (fire != null)
        {
            fire.transform.SetParent(ProtoArt.DetachedRoot, true);
            fire.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(fire.gameObject, 1.5f);
        }

        LeaveShell(charColor);
    }

    /// <summary>
    /// Online the Net layer must despawn through NGO rather than plain Destroy, otherwise the
    /// object is torn down on the host while clients keep a ghost. Offline this is just Destroy.
    /// </summary>
    [HideInInspector] public System.Action despawnHandler;

    void DespawnOrDestroy()
    {
        if (despawnHandler != null) despawnHandler();
        else Destroy(gameObject);
    }

    /// <summary>Flattened charred remains so the player can read where they have already cleared.</summary>
    void LeaveShell(Color c)
    {
        var shell = ProtoArt.Prim(PrimitiveType.Sphere, "EggShell", null, transform.position + Vector3.up * 0.06f,
                                  new Vector3(0.7f, 0.12f, 0.7f), ProtoArt.Lit(c, 0.05f), false, false);
        Destroy(shell, 25f);
    }

    /// <summary>Debug helper: force this egg to hatch right now.</summary>
    public void ForceHatch()
    {
        incubationTimer = incubationDuration;
        Hatch();
    }

    void OnDestroy()
    {
        if (bodyMat != null) Destroy(bodyMat);
    }
}
