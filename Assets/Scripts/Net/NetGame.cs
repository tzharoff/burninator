using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Replicates match state and drives the co-op restart.
///
/// Lives on the NetworkManager object as a scene-independent networked singleton. It re-attaches
/// itself whenever ArenaBootstrap rebuilds, because the GameManager is created fresh each time.
/// </summary>
public class NetGame : NetworkBehaviour
{
    struct MatchSnapshot : INetworkSerializable, System.IEquatable<MatchSnapshot>
    {
        public byte state;
        public float timeRemaining;
        public float timeSurvived;
        public int eggsDestroyed;
        public int eggsHatched;
        public int creaturesKilled;
        public int creaturesSpawned;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref state);
            s.SerializeValue(ref timeRemaining);
            s.SerializeValue(ref timeSurvived);
            s.SerializeValue(ref eggsDestroyed);
            s.SerializeValue(ref eggsHatched);
            s.SerializeValue(ref creaturesKilled);
            s.SerializeValue(ref creaturesSpawned);
        }

        public bool Equals(MatchSnapshot o) =>
            state == o.state && Mathf.Approximately(timeRemaining, o.timeRemaining)
            && eggsDestroyed == o.eggsDestroyed && eggsHatched == o.eggsHatched
            && creaturesKilled == o.creaturesKilled && creaturesSpawned == o.creaturesSpawned;
    }

    readonly NetworkVariable<MatchSnapshot> snapshot =
        new NetworkVariable<MatchSnapshot>(default, NetworkVariableReadPermission.Everyone,
                                           NetworkVariableWritePermission.Server);

    float pushTimer;
    const float PushInterval = 1f / 10f;

    /// <summary>Dedicated server only: how long the end screen stays up before the next match.</summary>
    const float PostMatchRestartSeconds = 12f;

    float restartTimer = -1f;
    bool idle;

    public override void OnNetworkSpawn()
    {
        NetLog.Info("NetGame spawned  IsServer=" + IsServer + ". Match state will now replicate.");
        Attach();
        ArenaBootstrap.OnArenaBuilt += Attach;
        snapshot.OnValueChanged += OnSnapshot;
    }

    public override void OnNetworkDespawn()
    {
        ArenaBootstrap.OnArenaBuilt -= Attach;
        snapshot.OnValueChanged -= OnSnapshot;
    }

    /// <summary>Wire the freshly built local systems into the network layer.</summary>
    void Attach()
    {
        var boot = ArenaBootstrap.Instance;
        if (boot == null) return;

        var net = NetworkBootstrap.Instance;

        if (IsServer && net != null)
        {
            if (boot.Spawner != null) boot.Spawner.networkEggFactory = net.SpawnEgg;
            boot.networkCreatureFactory = net.SpawnCreature;
        }

        if (boot.Game != null)
            boot.Game.onlineRestartHandler = ServerRestartMatch;
    }

    void Update()
    {
        var game = GameManager.Instance;
        if (game == null) return;
        if (!IsServer) return;

        PushSnapshot(game);

        // A host has a human on the end screen who can press R. A dedicated server does not, so it
        // has to drive its own lifecycle.
        if (NetState.Headless) ServerLifecycle(game);
    }

    void PushSnapshot(GameManager game)
    {
        pushTimer -= Time.unscaledDeltaTime;
        if (pushTimer > 0f) return;
        pushTimer = PushInterval;

        snapshot.Value = new MatchSnapshot
        {
            state = (byte)game.State,
            timeRemaining = game.TimeRemaining,
            timeSurvived = game.TimeSurvived,
            eggsDestroyed = game.EggsDestroyed,
            eggsHatched = game.EggsHatched,
            creaturesKilled = game.CreaturesKilled,
            creaturesSpawned = game.CreaturesSpawned
        };
    }

    /// <summary>
    /// Dedicated-server match lifecycle: reset when the arena empties out, and restart on a timer
    /// once a match ends.
    ///
    /// Every timer here runs on unscaled time deliberately. A frozen clock is one of the states
    /// this code exists to recover from, so it must not depend on that clock running.
    /// </summary>
    void ServerLifecycle(GameManager game)
    {
        int clients = NetworkManager != null ? NetworkManager.ConnectedClientsIds.Count : 0;

        if (clients == 0)
        {
            // Nobody is here. Reset once and idle, rather than leaving a finished or half-burned
            // arena for whoever connects next.
            if (!idle)
            {
                NetLog.Info("Last player left - resetting to a clean match and idling.");
                ServerRestartMatch();
                PlayerSlots.Reset();
                idle = true;
                restartTimer = -1f;
            }
            return;
        }

        idle = false;

        if (!game.IsOver) { restartTimer = -1f; return; }

        if (restartTimer < 0f)
        {
            restartTimer = PostMatchRestartSeconds;
            NetLog.Info("Match over - restarting in " + Mathf.RoundToInt(PostMatchRestartSeconds) + "s.");
        }

        restartTimer -= Time.unscaledDeltaTime;

        if (restartTimer <= 0f)
        {
            restartTimer = -1f;
            NetLog.Info("Restarting match.");
            ServerRestartMatch();
        }
    }

    void OnSnapshot(MatchSnapshot previous, MatchSnapshot current)
    {
        if (IsServer) return;

        var game = GameManager.Instance;
        if (game == null) return;

        game.ApplyReplicatedState((GameManager.MatchState)current.state, current.timeRemaining,
                                  current.timeSurvived, current.eggsDestroyed, current.eggsHatched,
                                  current.creaturesKilled, current.creaturesSpawned);

        // Freeze the client too when the match ends, so both machines show the same end screen.
        Time.timeScale = game.IsOver ? 0f : 1f;
    }

    // ---------------------------------------------------------------- restart

    /// <summary>
    /// Host-only. Rather than rebuilding the arena (which would fight NGO object lifetimes) this
    /// despawns every networked object, resets counters and respawns the players in place.
    /// </summary>
    void ServerRestartMatch()
    {
        if (!IsServer) return;

        var net = NetworkBootstrap.Instance;
        if (net != null) net.DespawnAllGameplayObjects();

        var game = GameManager.Instance;
        if (game != null) game.SoftReset();

        // Reset and reposition every connected player.
        var players = new List<NetPlayer>(FindObjectsByType<NetPlayer>(FindObjectsSortMode.None));
        for (int i = 0; i < players.Count; i++)
            players[i].ServerResetForNewMatch();

        Time.timeScale = 1f;
        ResumeClientRpc();
    }

    [ClientRpc]
    void ResumeClientRpc()
    {
        Time.timeScale = 1f;
        FirstPersonController.LockCursor(true);
    }
}
