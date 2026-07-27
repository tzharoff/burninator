using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Final-purge objective. Nurse eggs keep the shell armored; destroying them creates a short
/// vulnerability window. The Queen continually warns, then drops typed brood around the arena.
/// </summary>
public class QueenEggController : Burnable
{
    public static QueenEggController Instance { get; private set; }

    public float hatchDuration = 70f;
    public float vulnerableDuration = 10f;
    public float dropInterval = 8f;
    public int nurseCount = 3;
    public int broodPerDrop = 2;

    public float Hatch01 => Mathf.Clamp01(hatchTimer / Mathf.Max(1f, hatchDuration));
    public float TimeToHatch => Mathf.Max(0f, hatchDuration - hatchTimer);
    public bool IsVulnerable => vulnerabilityTimer > 0f;
    public bool HasHatched { get; private set; }
    public int NursesRemaining => nurses.Count;

    protected override float IncomingDamageMultiplier => IsVulnerable || HasHatched ? 1f : 0.03f;
    public override Vector3 AimPoint => transform.position + Vector3.up * 2f;

    readonly List<EggController> nurses = new List<EggController>();
    EggSpawner spawner;
    GameManager game;
    Transform body;
    Material bodyMat;
    Light glow;
    float hatchTimer;
    float dropTimer;
    float vulnerabilityTimer;
    float warningTimer;
    readonly List<Vector3> pendingDrops = new List<Vector3>();

    protected override void Awake()
    {
        Instance = this;
        base.Awake();

        bodyMat = ProtoArt.Emissive(new Color(0.32f, 0.08f, 0.38f), new Color(0.8f, 0.08f, 0.65f), 0.35f);
        var shell = ProtoArt.Prim(PrimitiveType.Sphere, "QueenShell", transform, new Vector3(0f, 2f, 0f),
                                  new Vector3(3.1f, 4f, 3.1f), bodyMat);
        body = shell.transform;
        ProtoArt.Prim(PrimitiveType.Sphere, "QueenRoot", transform, new Vector3(0f, 0.25f, 0f),
                      new Vector3(4.2f, 0.5f, 4.2f), ProtoArt.Lit(new Color(0.16f, 0.05f, 0.16f)), false);

        var lightGo = new GameObject("QueenGlow");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 2.4f, 0f);
        glow = lightGo.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.range = 16f;
        glow.intensity = 3f;
        glow.color = new Color(0.9f, 0.12f, 0.65f);
        glow.shadows = LightShadows.None;
    }

    public void Configure(GameManager owner, EggSpawner eggSpawner, int zone, float hp)
    {
        game = owner;
        spawner = eggSpawner;
        maxHealth = hp;
        health = hp;
        hatchDuration = Mathf.Max(42f, 72f - zone * 5f);
        broodPerDrop = zone >= 3 ? 3 : 2;
        dropInterval = Mathf.Max(5.5f, 9f - zone * 0.8f);
        dropTimer = 2.5f;
        SpawnNurses();
    }

    protected override void BurnableUpdate(float dt)
    {
        if (!HasAuthority) return;

        hatchTimer += dt * (1f + nurses.Count * 0.16f);
        bool vulnerabilityExpired = vulnerabilityTimer > 0f && vulnerabilityTimer - dt <= 0f;
        vulnerabilityTimer = Mathf.Max(0f, vulnerabilityTimer - dt);
        if (vulnerabilityExpired && !HasHatched) SpawnNurses();
        dropTimer -= dt;

        if (warningTimer > 0f)
        {
            warningTimer -= dt;
            if (warningTimer <= 0f) ResolveDrops();
        }
        else if (dropTimer <= 0f)
        {
            BeginDropWarning();
            dropTimer = dropInterval;
        }

        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.Lerp(2f, 8f, Hatch01));
        Color baseColor = IsVulnerable || HasHatched ? new Color(0.9f, 0.28f, 0.08f) : new Color(0.32f, 0.08f, 0.38f);
        bodyMat.color = Color.Lerp(baseColor, Color.black, 1f - Health01);
        ProtoArt.SetEmission(bodyMat, baseColor * (IsVulnerable ? 4f : 1.2f + pulse * 1.8f));
        glow.color = IsVulnerable ? new Color(1f, 0.35f, 0.08f) : new Color(0.9f, 0.12f, 0.65f);
        glow.intensity = Mathf.Lerp(2f, 6f, pulse);
        body.localScale = new Vector3(3.1f - pulse * 0.12f, 4f + pulse * 0.2f, 3.1f - pulse * 0.12f);

        if (!HasHatched && hatchTimer >= hatchDuration)
        {
            HasHatched = true;
            game.NotifyQueenHatched();
        }
    }

    void SpawnNurses()
    {
        nurses.Clear();
        float radius = 7f;
        for (int i = 0; i < nurseCount; i++)
        {
            float a = i * Mathf.PI * 2f / nurseCount + 0.35f;
            Vector3 p = transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
            var egg = spawner.SpawnEggAt(p, EggController.EggKind.Nurse);
            if (egg != null) nurses.Add(egg);
        }
    }

    public void NotifyNurseDestroyed(EggController nurse)
    {
        nurses.Remove(nurse);
        if (nurses.Count == 0)
        {
            vulnerabilityTimer = vulnerableDuration;
            ProtoAudio.PlayAt(ProtoAudio.Ignite, transform.position + Vector3.up * 2f, 1f, 0.65f);
        }
    }

    void BeginDropWarning()
    {
        pendingDrops.Clear();
        for (int i = 0; i < broodPerDrop; i++)
        {
            float a = Random.Range(0f, Mathf.PI * 2f);
            float r = Random.Range(8f, 16f);
            Vector3 p = new Vector3(Mathf.Cos(a) * r, 0.03f, Mathf.Sin(a) * r);
            pendingDrops.Add(p);
            DropWarning.Create(p);
        }
        warningTimer = 1.6f;
    }

    void ResolveDrops()
    {
        for (int i = 0; i < pendingDrops.Count; i++)
        {
            EggController.EggKind kind = Random.value < 0.38f
                ? EggController.EggKind.Skitterer
                : (game.CurrentZone >= 3 && Random.value < 0.35f ? EggController.EggKind.Tank : EggController.EggKind.Drone);
            spawner.SpawnEggAt(pendingDrops[i], kind);
        }
        pendingDrops.Clear();
    }

    protected override void OnDeath()
    {
        ProtoAudio.PlayAt(ProtoAudio.EggPop, transform.position + Vector3.up * 2f, 1.4f, 0.6f);
        var burst = ProtoArt.MakeBurst(ProtoArt.DetachedRoot, new Color(1f, 0.22f, 0.65f),
                                       new Color(1f, 0.55f, 0.08f), 0.8f, 10f, 2f, true);
        burst.transform.position = transform.position + Vector3.up * 2f;
        burst.Emit(90);
        Destroy(burst.gameObject, 3f);
        game.NotifyQueenDestroyed();
        Destroy(gameObject);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (bodyMat != null) Destroy(bodyMat);
    }
}
