using UnityEngine;

/// <summary>
/// Match state, score counters, win/lose, restart. Deliberately a single small class -
/// the prototype does not need an event bus.
/// </summary>
public class GameManager : MonoBehaviour
{
    public enum MatchState { Playing, Cleanup, Victory, Defeat, Queen, Transition }

    [Header("Match")]
    [Tooltip("Seconds the player must survive before the containment timer expires.")]
    public float matchDuration = 180f;

    [Tooltip("After the timer expires the player must also clear every remaining egg and creature to win.")]
    public bool requireCleanupToWin = true;

    public static GameManager Instance { get; private set; }

    public MatchState State { get; private set; } = MatchState.Playing;
    public float TimeRemaining { get; private set; }
    public float TimeSurvived { get; private set; }
    public int CurrentZone { get; private set; } = 1;
    public int TotalZones { get; set; } = 3;
    public bool QueenHatched { get; private set; }
    public float TransitionRemaining { get; private set; }

    public int EggsDestroyed { get; private set; }
    public int EggsHatched { get; private set; }
    public int CreaturesKilled { get; private set; }
    public int CreaturesSpawned { get; private set; }
    public float FuelConsumed => flamethrower != null ? flamethrower.TotalFuelConsumed : 0f;

    public bool AcceptsGameplayInput => State == MatchState.Playing || State == MatchState.Cleanup
                                     || State == MatchState.Queen || State == MatchState.Transition;
    public bool IsOver => State == MatchState.Victory || State == MatchState.Defeat;

    /// <summary>Assigned by ArenaBootstrap. Builds a creature at a world position.</summary>
    [HideInInspector] public System.Func<Vector3, CreatureController> creatureFactory;
    [HideInInspector] public System.Func<Vector3, CreatureController.CreatureKind, CreatureController> creatureVariantFactory;

    [HideInInspector] public FlamethrowerController flamethrower;
    [HideInInspector] public PlayerHealth playerHealth;
    [HideInInspector] public EggSpawner spawner;
    [HideInInspector] public Transform runtimeRoot;

    void Awake()
    {
        Instance = this;
        Time.timeScale = 1f;
    }

    // Bootstrap assigns tuning values right after AddComponent, i.e. after Awake has run,
    // so anything derived from those values must be initialised in Start.
    void Start()
    {
        TimeRemaining = matchDuration;
        if (spawner != null) spawner.currentZone = CurrentZone;
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Update()
    {
        if (IsOver)
        {
            if (Input.GetKeyDown(KeyCode.R)) Restart();
            return;
        }

        // Match state is authoritative. Clients receive it via NetGame and must not run this.
        if (!NetState.IsServer) return;

        float dt = Time.deltaTime;
        TimeSurvived += dt;

        if (State == MatchState.Playing)
        {
            TimeRemaining = Mathf.Max(0f, TimeRemaining - dt);
            if (TimeRemaining <= 0f)
            {
                if (!NetState.IsOnline)
                {
                    BeginQueen();
                }
                else if (requireCleanupToWin)
                {
                    State = MatchState.Cleanup;
                    if (spawner != null) spawner.spawningEnabled = false;
                }
                else EndMatch(true);
            }
        }
        else if (State == MatchState.Cleanup)
        {
            if (EggController.Active.Count == 0 && CreatureController.Active.Count == 0)
                EndMatch(true);
        }
        else if (State == MatchState.Transition)
        {
            TransitionRemaining -= dt;
            if (TransitionRemaining <= 0f) BeginNextZone();
        }
    }

    void BeginQueen()
    {
        State = MatchState.Queen;
        if (spawner != null) spawner.spawningEnabled = false;

        var go = new GameObject("QUEEN EGG");
        go.transform.SetParent(runtimeRoot != null ? runtimeRoot : transform, false);
        go.transform.position = Vector3.zero;
        var queen = go.AddComponent<QueenEggController>();
        queen.Configure(this, spawner, CurrentZone, 520f + (CurrentZone - 1) * 150f);
        ProtoAudio.Play2D(ProtoAudio.StingerLose, 0.55f, 0.72f);
    }

    public void NotifyQueenHatched()
    {
        QueenHatched = true;
        // Hatching is a survivable desperation phase: the shell stays open, but heavy guards join.
        for (int i = 0; i < 2 + CurrentZone; i++)
        {
            float a = i * Mathf.PI * 2f / (2 + CurrentZone);
            Vector3 p = new Vector3(Mathf.Cos(a), 0.2f, Mathf.Sin(a)) * 6f;
            creatureVariantFactory?.Invoke(p, CreatureController.CreatureKind.Tank);
        }
    }

    public void NotifyQueenDestroyed()
    {
        if (State != MatchState.Queen) return;

        if (CurrentZone >= TotalZones)
        {
            EndMatch(true);
            return;
        }

        State = MatchState.Transition;
        TransitionRemaining = 8f;
        ClearInfestation();
        flamethrower?.FillInstantly();
        playerHealth?.Heal(playerHealth.maxHealth * 0.3f);
    }

    void ClearInfestation()
    {
        var copy = new System.Collections.Generic.List<Burnable>(Burnable.All);
        for (int i = 0; i < copy.Count; i++)
        {
            var b = copy[i];
            if (b != null && !b.IsDead && !(b is QueenEggController)) b.Kill();
        }
    }

    void BeginNextZone()
    {
        CurrentZone++;
        QueenHatched = false;
        State = MatchState.Playing;
        TimeRemaining = matchDuration;
        if (spawner != null) spawner.BeginZone(CurrentZone);

        // A cheap but effective zone shift: the room becomes hotter and more hostile each floor.
        float t = (CurrentZone - 1f) / Mathf.Max(1f, TotalZones - 1f);
        RenderSettings.ambientLight = Color.Lerp(new Color(0.085f, 0.095f, 0.11f),
                                                new Color(0.16f, 0.045f, 0.035f), t);
        RenderSettings.fogColor = Color.Lerp(new Color(0.035f, 0.04f, 0.05f),
                                             new Color(0.09f, 0.018f, 0.025f), t);
    }

    void EndMatch(bool won)
    {
        if (IsOver) return;
        State = won ? MatchState.Victory : MatchState.Defeat;
        FirstPersonController.LockCursor(false);
        ProtoAudio.Play2D(won ? ProtoAudio.StingerWin : ProtoAudio.StingerLose, 0.7f);
        Time.timeScale = 0f;
    }

    /// <summary>
    /// In co-op the match only ends when every player is down, so a single death is survivable
    /// as long as your buddy is still standing.
    /// </summary>
    public void NotifyPlayerDied()
    {
        if (!NetState.IsServer) return;

        for (int i = 0; i < NetState.Players.Count; i++)
        {
            var p = NetState.Players[i];
            if (p == null) continue;
            var h = p.GetComponent<PlayerHealth>();
            if (h != null && !h.IsDead) return;   // someone is still alive
        }
        EndMatch(false);
    }

    // Counters are server-owned; NetGame replicates them to clients.
    public void NotifyEggDestroyed() { if (NetState.IsServer) EggsDestroyed++; }

    public void NotifyCreatureKilled() { if (NetState.IsServer) CreaturesKilled++; }

    public void NotifyEggHatched(Vector3 position, EggController.EggKind kind = EggController.EggKind.Drone)
    {
        if (!NetState.IsServer) return;

        EggsHatched++;
        if (creatureVariantFactory != null)
        {
            CreatureController.CreatureKind creatureKind = kind == EggController.EggKind.Skitterer
                ? CreatureController.CreatureKind.Skitterer
                : (kind == EggController.EggKind.Tank || kind == EggController.EggKind.Nurse
                    ? CreatureController.CreatureKind.Tank : CreatureController.CreatureKind.Drone);
            var c = creatureVariantFactory(position, creatureKind);
            if (c != null) CreaturesSpawned++;
        }
        else if (creatureFactory != null)
        {
            var c = creatureFactory(position);
            if (c != null) CreaturesSpawned++;
        }
    }

    /// <summary>Used by NetGame to push replicated values onto a client's GameManager.</summary>
    public void ApplyReplicatedState(MatchState state, float timeRemaining, float timeSurvived,
                                     int destroyed, int hatched, int killed, int spawned)
    {
        bool wasOver = IsOver;
        State = state;
        TimeRemaining = timeRemaining;
        TimeSurvived = timeSurvived;
        EggsDestroyed = destroyed;
        EggsHatched = hatched;
        CreaturesKilled = killed;
        CreaturesSpawned = spawned;

        if (!wasOver && IsOver)
        {
            FirstPersonController.LockCursor(false);
            ProtoAudio.Play2D(State == MatchState.Victory ? ProtoAudio.StingerWin : ProtoAudio.StingerLose, 0.7f);
        }
    }

    /// <summary>
    /// Installed by NetGame. Online we never tear down and rebuild the arena - that would fight
    /// NGO's object lifetime - so the Net layer performs a soft reset instead.
    /// </summary>
    [HideInInspector] public System.Action onlineRestartHandler;

    public void Restart()
    {
        Time.timeScale = 1f;

        if (NetState.IsOnline)
        {
            // Only the host may restart the match; a client pressing R does nothing.
            if (NetState.IsServer) onlineRestartHandler?.Invoke();
            return;
        }

        if (ArenaBootstrap.Instance != null) ArenaBootstrap.Instance.Rebuild();
    }

    /// <summary>
    /// Reset the match in place, without rebuilding the arena. Used by the online restart path.
    /// The caller is responsible for despawning eggs and creatures first.
    /// </summary>
    public void SoftReset()
    {
        State = MatchState.Playing;
        TimeRemaining = matchDuration;
        TimeSurvived = 0f;
        EggsDestroyed = 0;
        EggsHatched = 0;
        CreaturesKilled = 0;
        CreaturesSpawned = 0;
        CurrentZone = 1;
        QueenHatched = false;
        Time.timeScale = 1f;

        if (spawner != null)
        {
            spawner.spawningEnabled = true;
            spawner.ResetRun();
        }

        FirstPersonController.LockCursor(true);
    }
}
