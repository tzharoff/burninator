using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Owns the pressure curve: how many eggs exist, how often new ones appear, and how fast they cook.
/// Everything here is a dial - this is the script to fight with when the prototype feels wrong.
/// </summary>
public class EggSpawner : MonoBehaviour
{
    [Header("Population")]
    [Tooltip("Eggs already present when the match starts.")]
    public int initialEggCount = 6;

    [Tooltip("Hard cap on simultaneously active eggs.")]
    public int maxActiveEggs = 12;

    [Tooltip("How many of the initial eggs are forced into one tight cluster, so the player runs " +
             "into the multi-egg sweep opportunity in the first few seconds. 0 = fully random.")]
    public int initialClusterSeed = 3;

    [Header("Pacing")]
    [Tooltip("Seconds between new eggs at the start of the match.")]
    public float spawnInterval = 7f;

    [Tooltip("Seconds between new eggs by the end of the match. Escalation is a lerp between the two.")]
    public float finalSpawnInterval = 3.2f;

    [Tooltip("Seconds before the first mid-match spawn.")]
    public float firstSpawnDelay = 5f;

    [Header("Incubation")]
    [Tooltip("Shortest incubation time at match start.")]
    public float incubationMin = 12f;

    [Tooltip("Longest incubation time at match start.")]
    public float incubationMax = 25f;

    [Tooltip("Incubation times are multiplied by this by the end of the match. Lower = nastier.")]
    [Range(0.25f, 1f)] public float incubationEndScale = 0.6f;

    [Header("Egg Stats")]
    [Tooltip("Egg health. With 40 dps direct flame, 100 hp is about 2.5s of contact.")]
    public float eggHealth = 100f;

    [Tooltip("Seconds of flame contact before an egg ignites.")]
    public float eggIgniteSeconds = 1f;

    [Tooltip("How long an ignited egg keeps burning without further contact.")]
    public float eggBurnDuration = 2f;

    [Tooltip("Damage per second while an egg is burning.")]
    public float eggBurnDamagePerSecond = 20f;

    [Tooltip("Setting an egg on fire stops its incubation clock. Rewards committing to a target.")]
    public bool burningPausesIncubation = true;

    [Header("Placement")]
    [Tooltip("New eggs never spawn closer than this to the player.")]
    public float minSpawnDistanceFromPlayer = 7f;

    [Tooltip("A spawn point counts as occupied if an egg is within this radius.")]
    public float spawnPointClearance = 1.1f;

    [Tooltip("Draw spawn points as gizmos in the Scene view.")]
    public bool drawSpawnGizmos = true;

    [HideInInspector] public bool spawningEnabled = true;
    [HideInInspector] public Transform player;
    [HideInInspector] public Transform eggParent;
    [HideInInspector] public List<Transform> spawnPoints = new List<Transform>();

    /// <summary>Cluster points in groups of <see cref="clusterSize"/>, in order. Set by ArenaBootstrap.</summary>
    [HideInInspector] public List<Transform> clusterPoints = new List<Transform>();
    [HideInInspector] public int clusterSize = 3;
    [HideInInspector] public int currentZone = 1;

    float timer;
    float elapsed;
    readonly List<Transform> candidates = new List<Transform>();

    /// <summary>
    /// Installed by the Net layer. When set, eggs are created as networked objects instead of
    /// plain local ones. Offline this stays null and nothing changes.
    /// </summary>
    [HideInInspector] public System.Func<Vector3, EggController> networkEggFactory;

    void Start() => ResetRun();

    /// <summary>Restart the spawn schedule and lay down the opening batch. Server/offline only.</summary>
    public void ResetRun()
    {
        elapsed = 0f;
        timer = firstSpawnDelay;

        if (!NetState.IsServer) return;

        // Guarantee the player meets a cluster early - roasting three eggs in one sweep is the
        // single most important thing this prototype is trying to find out about.
        int seeded = 0;
        if (initialClusterSeed > 0 && clusterPoints.Count >= clusterSize)
        {
            int clusterCount = clusterPoints.Count / clusterSize;
            int chosen = Random.Range(0, clusterCount);
            for (int i = 0; i < clusterSize && seeded < initialClusterSeed && seeded < initialEggCount; i++)
            {
                SpawnEggAt(clusterPoints[chosen * clusterSize + i].position, RollKind());
                seeded++;
            }
        }

        for (int i = seeded; i < initialEggCount; i++)
            SpawnOne(ignorePlayerDistance: false);
    }

    void Update()
    {
        if (!spawningEnabled) return;
        if (!NetState.IsServer) return;   // clients receive eggs from the host, they never spawn them
        if (GameManager.Instance != null && !GameManager.Instance.AcceptsGameplayInput) return;

        float dt = Time.deltaTime;
        elapsed += dt;
        timer -= dt;

        if (timer <= 0f)
        {
            timer = CurrentInterval;
            if (EggController.Active.Count < maxActiveEggs)
                SpawnOne(ignorePlayerDistance: false);
        }
    }

    /// <summary>0 at match start, 1 at the end of the containment timer.</summary>
    public float Progress01
    {
        get
        {
            float dur = GameManager.Instance != null ? GameManager.Instance.matchDuration : 180f;
            return Mathf.Clamp01(elapsed / Mathf.Max(1f, dur));
        }
    }

    public float CurrentInterval => Mathf.Lerp(spawnInterval, finalSpawnInterval, Progress01);

    public float NextSpawnIn => Mathf.Max(0f, timer);

    /// <summary>Pick a legal spawn point and grow an egg out of it.</summary>
    public EggController SpawnOne(bool ignorePlayerDistance)
    {
        Transform point = PickSpawnPoint(ignorePlayerDistance);
        if (point == null) return null;
        return SpawnEggAt(point.position, RollKind());
    }

    public EggController SpawnEggAt(Vector3 position)
        => SpawnEggAt(position, RollKind());

    public EggController SpawnEggAt(Vector3 position, EggController.EggKind kind)
    {
        if (!NetState.IsServer) return null;

        EggController egg;

        if (networkEggFactory != null)
        {
            // Online: the Net layer instantiates the registered egg prefab and spawns it,
            // which replicates it to every client.
            egg = networkEggFactory(position);
            if (egg == null) return null;
            egg.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        }
        else
        {
            var go = new GameObject("Egg");
            go.transform.SetParent(eggParent != null ? eggParent : transform, true);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            egg = go.AddComponent<EggController>();
        }

        egg.burningPausesIncubation = burningPausesIncubation;
        egg.ConfigureVariant(kind);

        float scale = Mathf.Lerp(1f, incubationEndScale, Progress01);
        float incubation = Random.Range(incubationMin, incubationMax) * scale;
        float hp = eggHealth;
        float ignite = eggIgniteSeconds;

        if (kind == EggController.EggKind.Skitterer)
        {
            incubation *= 0.62f;
            hp *= 0.62f;
            ignite *= 0.65f;
        }
        else if (kind == EggController.EggKind.Tank)
        {
            incubation *= 1.35f;
            hp *= 1.75f;
            ignite *= 1.45f;
        }
        else if (kind == EggController.EggKind.Nurse)
        {
            incubation = 999f;
            hp *= 1.2f;
            ignite *= 0.9f;
        }

        egg.Configure(incubation, hp, ignite, eggBurnDuration, eggBurnDamagePerSecond);

        // Dust puff so eggs never just blink into existence.
        var puff = ProtoArt.MakeBurst(ProtoArt.DetachedRoot, new Color(0.35f, 0.4f, 0.3f), new Color(0.15f, 0.16f, 0.14f),
                                      0.3f, 2.2f, 0.9f, false);
        puff.transform.position = position + Vector3.up * 0.2f;
        puff.Emit(14);
        Destroy(puff.gameObject, 2f);

        return egg;
    }

    EggController.EggKind RollKind()
    {
        float r = Random.value;
        if (currentZone >= 3 && r < 0.22f) return EggController.EggKind.Tank;
        if (currentZone >= 2 && r < (currentZone >= 3 ? 0.52f : 0.32f))
            return EggController.EggKind.Skitterer;
        return EggController.EggKind.Drone;
    }

    public void BeginZone(int zone)
    {
        currentZone = Mathf.Max(1, zone);
        spawningEnabled = true;
        ResetRun();
    }

    Transform PickSpawnPoint(bool ignorePlayerDistance)
    {
        candidates.Clear();
        for (int i = 0; i < spawnPoints.Count; i++)
        {
            var p = spawnPoints[i];
            if (p == null) continue;

            if (!ignorePlayerDistance && TooCloseToAnyPlayer(p.position)) continue;

            if (IsOccupied(p.position)) continue;
            candidates.Add(p);
        }

        if (candidates.Count == 0)
        {
            // Fall back to any unoccupied point, ignoring the player-distance rule.
            for (int i = 0; i < spawnPoints.Count; i++)
                if (spawnPoints[i] != null && !IsOccupied(spawnPoints[i].position))
                    candidates.Add(spawnPoints[i]);
        }

        if (candidates.Count == 0) return null;
        return candidates[Random.Range(0, candidates.Count)];
    }

    /// <summary>
    /// Checks every player, not just one, so eggs never pop into existence next to either
    /// co-op player. Offline the list holds exactly one transform.
    /// </summary>
    bool TooCloseToAnyPlayer(Vector3 pos)
    {
        float r2 = minSpawnDistanceFromPlayer * minSpawnDistanceFromPlayer;

        for (int i = 0; i < NetState.Players.Count; i++)
        {
            var p = NetState.Players[i];
            if (p == null) continue;
            Vector3 d = p.position - pos;
            d.y = 0f;
            if (d.sqrMagnitude < r2) return true;
        }

        // Fall back to the explicitly wired transform if the registry is somehow empty.
        if (NetState.Players.Count == 0 && player != null)
        {
            Vector3 d = player.position - pos;
            d.y = 0f;
            if (d.sqrMagnitude < r2) return true;
        }
        return false;
    }

    bool IsOccupied(Vector3 pos)
    {
        float r2 = spawnPointClearance * spawnPointClearance;
        for (int i = 0; i < EggController.Active.Count; i++)
        {
            var e = EggController.Active[i];
            if (e == null) continue;
            if ((e.transform.position - pos).sqrMagnitude < r2) return true;
        }
        return false;
    }

    void OnDrawGizmos()
    {
        if (!drawSpawnGizmos) return;
        Gizmos.color = new Color(0.6f, 1f, 0.4f, 0.75f);
        for (int i = 0; i < spawnPoints.Count; i++)
        {
            if (spawnPoints[i] == null) continue;
            Gizmos.DrawWireSphere(spawnPoints[i].position + Vector3.up * 0.4f, 0.45f);
        }
    }
}
