using UnityEngine;

/// <summary>
/// Match state, score counters, win/lose, restart. Deliberately a single small class -
/// the prototype does not need an event bus.
/// </summary>
public class GameManager : MonoBehaviour
{
    public enum MatchState { Playing, Cleanup, Victory, Defeat }

    [Header("Match")]
    [Tooltip("Seconds the player must survive before the containment timer expires.")]
    public float matchDuration = 180f;

    [Tooltip("After the timer expires the player must also clear every remaining egg and creature to win.")]
    public bool requireCleanupToWin = true;

    public static GameManager Instance { get; private set; }

    public MatchState State { get; private set; } = MatchState.Playing;
    public float TimeRemaining { get; private set; }
    public float TimeSurvived { get; private set; }

    public int EggsDestroyed { get; private set; }
    public int EggsHatched { get; private set; }
    public int CreaturesKilled { get; private set; }
    public int CreaturesSpawned { get; private set; }
    public float FuelConsumed => flamethrower != null ? flamethrower.TotalFuelConsumed : 0f;

    public bool AcceptsGameplayInput => State == MatchState.Playing || State == MatchState.Cleanup;
    public bool IsOver => State == MatchState.Victory || State == MatchState.Defeat;

    /// <summary>Assigned by ArenaBootstrap. Builds a creature at a world position.</summary>
    [HideInInspector] public System.Func<Vector3, CreatureController> creatureFactory;

    [HideInInspector] public FlamethrowerController flamethrower;
    [HideInInspector] public PlayerHealth playerHealth;
    [HideInInspector] public EggSpawner spawner;

    void Awake()
    {
        Instance = this;
        Time.timeScale = 1f;
    }

    // Bootstrap assigns tuning values right after AddComponent, i.e. after Awake has run,
    // so anything derived from those values must be initialised in Start.
    void Start() => TimeRemaining = matchDuration;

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
                if (requireCleanupToWin)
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

    public void NotifyEggHatched(Vector3 position)
    {
        if (!NetState.IsServer) return;

        EggsHatched++;
        if (creatureFactory != null)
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
        Time.timeScale = 1f;

        if (spawner != null)
        {
            spawner.spawningEnabled = true;
            spawner.ResetRun();
        }

        FirstPersonController.LockCursor(true);
    }
}
