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

        if (IsServer)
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
            players[i].ServerResetForNewMatch(i);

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
