using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hatchling. Exists to punish eggs you failed to reach. Deliberately dumb: walk at the player,
/// bite when close, catch fire and die. No NavMesh - two whisker casts are enough in an open arena.
/// </summary>
public class CreatureController : Burnable
{
    public enum CreatureKind { Drone, Skitterer, Tank }

    [Header("Variant")]
    public CreatureKind kind = CreatureKind.Drone;
    [Header("Creature")]
    [Tooltip("Metres per second while chasing.")]
    public float moveSpeed = 3.5f;

    [Tooltip("Distance at which it can bite the player.")]
    public float attackRange = 1.25f;

    [Tooltip("Damage per bite.")]
    public float attackDamage = 10f;

    [Tooltip("Seconds between bites.")]
    public float attackInterval = 1f;

    [Tooltip("Speed multiplier while on fire. Burning creatures stagger, which is the reward for tagging them.")]
    [Range(0.1f, 1f)] public float burningSpeedMultiplier = 0.55f;

    [Tooltip("How far ahead it looks for walls when steering.")]
    public float whiskerLength = 1.6f;

    public float gravity = -20f;

    public static readonly List<CreatureController> Active = new List<CreatureController>();

    [HideInInspector] public Transform target;
    [HideInInspector] public PlayerHealth targetHealth;

    CharacterController cc;
    Transform body;
    Material bodyMat;
    Material eyeMat;
    Light glow;
    ParticleSystem fire;
    ParticleSystem deathBurst;

    float attackTimer;
    float retargetTimer;
    float verticalVel;
    float spawnT;
    float hitFlash;
    Vector3 baseBodyScale;
    Color variantColor = new Color(0.36f, 0.44f, 0.28f);

    public override Vector3 AimPoint => body != null ? body.position : transform.position + Vector3.up * 0.55f;

    protected override void Awake()
    {
        base.Awake();

        cc = gameObject.AddComponent<CharacterController>();
        cc.radius = 0.34f;
        cc.height = 1.05f;
        cc.center = new Vector3(0f, 0.55f, 0f);
        cc.slopeLimit = 60f;
        cc.stepOffset = 0.35f;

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
        bodyMat = ProtoArt.Emissive(new Color(0.36f, 0.44f, 0.28f), Color.black, 0.35f);
        eyeMat = ProtoArt.Emissive(new Color(0.7f, 0.1f, 0.08f), new Color(2.2f, 0.25f, 0.1f), 0.8f);

        var go = ProtoArt.Prim(PrimitiveType.Capsule, "CreatureBody", transform, new Vector3(0f, 0.55f, 0f),
                               new Vector3(0.62f, 0.42f, 0.62f), bodyMat, false);
        body = go.transform;
        body.localRotation = Quaternion.Euler(90f, 0f, 0f); // lie the capsule down so it reads as a crawler
        baseBodyScale = body.localScale;

        ProtoArt.Prim(PrimitiveType.Sphere, "EyeL", transform, new Vector3(-0.13f, 0.68f, 0.34f),
                      new Vector3(0.14f, 0.14f, 0.14f), eyeMat, false, false);
        ProtoArt.Prim(PrimitiveType.Sphere, "EyeR", transform, new Vector3(0.13f, 0.68f, 0.34f),
                      new Vector3(0.14f, 0.14f, 0.14f), eyeMat, false, false);

        // Four stubby legs, purely for silhouette.
        var legMat = ProtoArt.Lit(new Color(0.22f, 0.26f, 0.18f));
        for (int i = 0; i < 4; i++)
        {
            float x = (i % 2 == 0) ? -0.24f : 0.24f;
            float z = (i < 2) ? 0.22f : -0.22f;
            ProtoArt.Prim(PrimitiveType.Cube, "Leg", transform, new Vector3(x, 0.18f, z),
                          new Vector3(0.1f, 0.36f, 0.1f), legMat, false, false);
        }

        var lgo = new GameObject("CreatureGlow");
        lgo.transform.SetParent(transform, false);
        lgo.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        glow = lgo.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.range = 3.5f;
        glow.intensity = 0.35f;
        glow.color = new Color(1f, 0.25f, 0.1f);
        glow.shadows = LightShadows.None;

        fire = ProtoArt.MakeBodyFire(transform, 0.38f);
        fire.transform.localPosition = new Vector3(0f, 0.5f, 0f);

        deathBurst = ProtoArt.MakeBurst(transform, new Color(1f, 0.5f, 0.1f), new Color(0.25f, 0.2f, 0.18f),
                                        0.2f, 4f, 0.8f, true);
        deathBurst.transform.localPosition = new Vector3(0f, 0.5f, 0f);
    }

    public void Configure(float hp, float speed, float damage, float interval,
                          float igniteSeconds, float burnSeconds, float burnDps)
    {
        maxHealth = hp;
        moveSpeed = speed;
        attackDamage = damage;
        attackInterval = interval;
        heatToIgnite = igniteSeconds;
        burnDuration = burnSeconds;
        burnDamagePerSecond = burnDps;
        health = maxHealth;
    }

    public void ConfigureVariant(CreatureKind newKind)
    {
        kind = newKind;
        switch (kind)
        {
            case CreatureKind.Skitterer:
                variantColor = new Color(0.72f, 0.12f, 0.08f);
                baseBodyScale = new Vector3(0.48f, 0.30f, 0.56f);
                cc.radius = 0.25f;
                cc.height = 0.72f;
                cc.center = new Vector3(0f, 0.38f, 0f);
                gameObject.name = "Skitterer";
                break;
            case CreatureKind.Tank:
                variantColor = new Color(0.10f, 0.28f, 0.62f);
                baseBodyScale = new Vector3(0.9f, 0.58f, 0.9f);
                cc.radius = 0.48f;
                cc.height = 1.25f;
                cc.center = new Vector3(0f, 0.63f, 0f);
                gameObject.name = "Tank";
                break;
            default:
                variantColor = new Color(0.36f, 0.44f, 0.28f);
                gameObject.name = "Drone";
                break;
        }
        if (bodyMat != null) bodyMat.color = variantColor;
        if (body != null) body.localScale = baseBodyScale;

        // Drone only for now. Deliberately here rather than in BuildVisuals: Awake runs before the
        // spawner has said which kind this is, so the primitives are always built first and the
        // mesh replaces them.
        var boot = ArenaBootstrap.Instance;
        if (kind == CreatureKind.Drone && boot != null && boot.droneModel != null)
            ApplyModel(boot.droneModel, boot.droneModelScale, boot.droneModelRotation);
    }

    /// <summary>
    /// Swap the primitive silhouette for an imported mesh, keeping every burn reaction working.
    /// </summary>
    void ApplyModel(GameObject modelPrefab, float scale, Vector3 euler)
    {
        // Only the parts the mesh stands in for. The glow light, body fire and death burst are
        // separate children and have to survive.
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var child = transform.GetChild(i);
            if (child.name == "CreatureBody" || child.name == "EyeL"
                || child.name == "EyeR" || child.name == "Leg")
                Destroy(child.gameObject);
        }

        var go = Instantiate(modelPrefab, transform);
        go.name = "CreatureModel";
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = Vector3.one * Mathf.Max(0.01f, scale);

        body = go.transform;
        baseBodyScale = body.localScale;

        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;

        // Burn feedback writes colour and emission straight onto bodyMat every frame. The imported
        // material is shared across every drone in the scene, so writing to it would char the whole
        // brood the moment one caught fire. Clone it once per creature - that keeps the texture,
        // unlike pointing bodyMat at a generated material - and hand the clone to every renderer.
        bodyMat = new Material(renderers[0].sharedMaterial);
        for (int i = 0; i < renderers.Length; i++) renderers[i].material = bodyMat;

        // The primitive drone was tinted green because it had no texture. Charring lerps from
        // variantColor toward black, so white keeps the mesh reading as itself until it burns.
        variantColor = Color.white;
        bodyMat.color = variantColor;
    }

    protected override void BurnableUpdate(float dt)
    {
        spawnT = Mathf.Min(1f, spawnT + dt * 3f);
        hitFlash = Mathf.Max(0f, hitFlash - dt * 4f);

        // Remote clients do not simulate creatures at all - NetworkTransform moves them and the
        // replicated burn state drives the visuals.
        if (!HasAuthority)
        {
            UpdateLook(dt);
            return;
        }

        if (GameManager.Instance != null && !GameManager.Instance.AcceptsGameplayInput)
        {
            ApplyGravityOnly(dt);
            UpdateLook(dt);
            return;
        }

        // Re-acquire periodically so creatures switch to whichever player is closer, and so they
        // give up on a downed player. Offline there is exactly one player, so this is a no-op.
        retargetTimer -= dt;
        if (retargetTimer <= 0f)
        {
            retargetTimer = 0.4f;
            AcquireTarget();
        }

        if (target == null)
        {
            ApplyGravityOnly(dt);
            UpdateLook(dt);
            return;
        }

        Vector3 toTarget = target.position - transform.position;
        toTarget.y = 0f;
        float dist = toTarget.magnitude;
        Vector3 dir = dist > 0.001f ? toTarget / dist : Vector3.zero;

        // Steer around whatever is directly ahead.
        dir = Steer(dir);

        float speed = moveSpeed * (IsBurning ? burningSpeedMultiplier : 1f) * Mathf.SmoothStep(0.2f, 1f, spawnT);

        if (dist > attackRange * 0.85f)
        {
            verticalVel += gravity * dt;
            Vector3 motion = dir * speed + Vector3.up * verticalVel;
            cc.Move(motion * dt);
            if (cc.isGrounded && verticalVel < 0f) verticalVel = -2f;
        }
        else
        {
            ApplyGravityOnly(dt);
        }

        if (dir.sqrMagnitude > 0.001f)
        {
            Quaternion want = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.z), Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, want, 1f - Mathf.Exp(-9f * dt));
        }

        attackTimer -= dt;
        if (dist <= attackRange && attackTimer <= 0f)
        {
            attackTimer = attackInterval;
            if (targetHealth != null) targetHealth.TakeDamage(attackDamage, transform.position);
            hitFlash = 1f;
        }

        UpdateLook(dt);
    }

    /// <summary>Pick the nearest living player. Falls back to keeping the current target.</summary>
    void AcquireTarget()
    {
        var t = NetState.NearestPlayer(transform.position);
        if (t == null) return;
        if (t == target) return;

        target = t;
        targetHealth = t.GetComponent<PlayerHealth>();
    }

    void ApplyGravityOnly(float dt)
    {
        verticalVel += gravity * dt;
        cc.Move(Vector3.up * verticalVel * dt);
        if (cc.isGrounded && verticalVel < 0f) verticalVel = -2f;
    }

    readonly RaycastHit[] whiskerBuf = new RaycastHit[8];

    Vector3 Steer(Vector3 desired)
    {
        if (!Blocked(desired)) return desired;

        // Try sliding left and right around the obstruction.
        for (int deg = 35; deg <= 100; deg += 25)
        {
            Vector3 left = Quaternion.Euler(0f, -deg, 0f) * desired;
            if (!Blocked(left)) return left;
            Vector3 right = Quaternion.Euler(0f, deg, 0f) * desired;
            if (!Blocked(right)) return right;
        }
        return desired;
    }

    bool Blocked(Vector3 dir)
    {
        Vector3 origin = transform.position + Vector3.up * 0.55f;
        int n = Physics.SphereCastNonAlloc(origin, 0.3f, dir, whiskerBuf, whiskerLength, ~0,
                                           QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = whiskerBuf[i].collider;
            if (c == null) continue;
            if (c.transform.IsChildOf(transform)) continue;              // never steer around ourselves
            if (target != null && c.transform.IsChildOf(target)) continue; // never steer around the player
            return true;
        }
        return false;
    }

    void UpdateLook(float dt)
    {
        float scuttle = 1f + Mathf.Sin(Time.time * 11f) * 0.06f;
        float spawn = Mathf.SmoothStep(0.15f, 1f, spawnT);
        body.localScale = new Vector3(baseBodyScale.x * scuttle, baseBodyScale.y, baseBodyScale.z / scuttle) * spawn;

        float charT = 1f - Health01;
        bodyMat.color = Color.Lerp(variantColor, new Color(0.1f, 0.09f, 0.085f), charT);

        Color emis = Color.black;
        if (Heat01 > 0f) emis += new Color(1f, 0.45f, 0.06f) * Mathf.Pow(Heat01, 1.3f) * 2.6f;
        if (IsBurning) emis += new Color(1f, 0.5f, 0.1f) * (1.2f + 0.8f * Mathf.Sin(Time.time * 22f));
        if (IsBeingFlamed) emis += Color.white * 0.5f;
        if (hitFlash > 0f) emis += new Color(1f, 0.15f, 0.1f) * hitFlash * 1.5f;
        ProtoArt.SetEmission(bodyMat, emis);

        glow.intensity = Mathf.Lerp(glow.intensity, 0.35f + Heat01 * 2f + (IsBurning ? 3f : 0f),
                                    1f - Mathf.Exp(-12f * dt));
    }

    protected override void OnIgnite()
    {
        if (fire != null) fire.Play();
        ProtoAudio.PlayAt(ProtoAudio.Ignite, transform.position, 0.55f, Random.Range(1.0f, 1.2f));
    }

    protected override void OnBurnedOut()
    {
        if (fire != null) fire.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    /// <summary>Replicated burn state, pushed in by the Net layer on remote clients.</summary>
    [HideInInspector] public bool netRemote;
    [HideInInspector] public float netHeat01;
    [HideInInspector] public float netHealth01;
    [HideInInspector] public bool netBurning;
    [HideInInspector] public bool netBeingFlamed;

    public override float Heat01 => netRemote ? Mathf.Clamp01(netHeat01) : base.Heat01;
    public override float Health01 => netRemote ? Mathf.Clamp01(netHealth01) : base.Health01;
    public override bool IsBurning => netRemote ? netBurning : base.IsBurning;
    public override bool IsBeingFlamed => netRemote ? netBeingFlamed : base.IsBeingFlamed;

    /// <summary>Online the Net layer despawns through NGO instead of plain Destroy.</summary>
    [HideInInspector] public System.Action despawnHandler;

    /// <summary>Client-side: play the death show without touching authoritative state.</summary>
    public void PlayRemoteDeath() => SpawnDeathEffects();

    protected override void OnDeath()
    {
        SpawnDeathEffects();

        if (GameManager.Instance != null) GameManager.Instance.NotifyCreatureKilled();

        Active.Remove(this);
        if (despawnHandler != null) despawnHandler();
        else Destroy(gameObject);
    }

    void SpawnDeathEffects()
    {
        ProtoAudio.PlayAt(ProtoAudio.CreatureDie, transform.position, 0.7f, Random.Range(0.9f, 1.15f));

        if (deathBurst != null)
        {
            deathBurst.transform.SetParent(ProtoArt.DetachedRoot, true);
            deathBurst.Emit(22);
            Destroy(deathBurst.gameObject, 1.5f);
        }
        if (fire != null)
        {
            fire.transform.SetParent(ProtoArt.DetachedRoot, true);
            fire.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(fire.gameObject, 1.5f);
        }

        var husk = ProtoArt.Prim(PrimitiveType.Sphere, "CreatureHusk", null, transform.position + Vector3.up * 0.1f,
                                 new Vector3(0.55f, 0.16f, 0.55f), ProtoArt.Lit(new Color(0.08f, 0.075f, 0.07f), 0.05f),
                                 false, false);
        Destroy(husk, 20f);
    }

    void OnDestroy()
    {
        if (bodyMat != null) Destroy(bodyMat);
        if (eyeMat != null) Destroy(eyeMat);
    }
}
