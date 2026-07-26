using Unity.Netcode;
using UnityEngine;

/// <summary>
/// One per connected player. On the owning machine it grows the full first-person rig; on every
/// other machine it grows a simple visible body. Health is server-authoritative; movement is
/// owner-authoritative (via ClientNetworkTransform) so your own aim never rubber-bands.
///
/// Flame is resolved on the host: the owner reports where its nozzle is pointing and the host runs
/// the same cone test it runs for itself. One RPC per firing frame per player.
/// </summary>
public class NetPlayer : NetworkBehaviour
{
    readonly NetworkVariable<float> netHealth =
        new NetworkVariable<float>(100f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    PlayerHealth health;
    FlamethrowerController flamer;
    GrenadeThrower grenades;

    // Server-side record of this player's last reported flame state.
    bool srvFiring;
    Vector3 srvOrigin, srvForward;
    float srvStaleTimer;

    public override void OnNetworkSpawn()
    {
        NetLog.Info("NetPlayer spawned  owner=" + OwnerClientId + "  IsOwner=" + IsOwner
                  + "  IsServer=" + IsServer);

        var boot = ArenaBootstrap.Instance;
        if (boot == null)
        {
            NetLog.Error("NetPlayer spawned with no ArenaBootstrap - the arena was not built first.");
            return;
        }

        transform.position = boot.PlayerSpawnPosition((int)OwnerClientId);

        if (IsOwner) { BuildLocalRig(boot); NetLog.Info("Built LOCAL player rig."); }
        else { BuildRemoteBody(boot); NetLog.Info("Built REMOTE avatar for the other player."); }

        netHealth.OnValueChanged += OnHealthReplicated;

        if (IsServer && health != null) netHealth.Value = health.maxHealth;
    }

    public override void OnNetworkDespawn()
    {
        netHealth.OnValueChanged -= OnHealthReplicated;
        NetState.UnregisterPlayer(transform);
    }

    void BuildLocalRig(ArenaBootstrap boot)
    {
        boot.BuildLocalPlayerRig(gameObject, out flamer, out health, out DebugTools debug);
        boot.AttachLocalPlayer(transform, flamer, health);

        grenades = GetComponent<GrenadeThrower>();
        health.isLocalPlayer = true;

        // Now that a controllable rig exists, take the mouse.
        FirstPersonController.LockCursor(true);

        // Grenades always go through the network layer so both machines see the same one.
        if (grenades != null) grenades.networkThrowHandler = RequestThrow;

        // A joined client does not own the simulation, so its health arrives by replication and
        // its flame is resolved on the host.
        if (!IsServer)
        {
            health.netRemote = true;
            flamer.fireIntentSink = SendFireIntent;
        }
    }

    void BuildRemoteBody(ArenaBootstrap boot)
    {
        health = boot.BuildRemoteAvatar(gameObject);
        health.isLocalPlayer = false;
        health.netRemote = true;
    }

    void OnHealthReplicated(float previous, float current)
    {
        // The server already applied it locally; everyone else mirrors it.
        if (IsServer) return;
        if (health != null) health.ApplyReplicatedHealth(current);
    }

    void Update()
    {
        if (!IsServer) return;

        // Publish authoritative health for this player.
        if (health != null && !Mathf.Approximately(netHealth.Value, health.Health))
            netHealth.Value = health.Health;

        // Resolve a remote player's flame using this build's tuning values.
        if (IsOwner) return;   // the host's own flame is applied directly by its FlamethrowerController

        srvStaleTimer -= Time.deltaTime;
        if (srvStaleTimer <= 0f) srvFiring = false;   // stop cooking if intent updates stop arriving

        if (!srvFiring) return;

        var boot = ArenaBootstrap.Instance;
        if (boot == null) return;

        FlamethrowerController.ApplyFlameCone(srvOrigin, srvForward, boot.flameRange, boot.flameConeAngle,
                                              boot.flameDamagePerSecond, boot.flameEdgeMultiplier,
                                              boot.flameRangeMultiplier, transform, Time.deltaTime, null);
    }

    // ---------------------------------------------------------------- owner -> server

    void SendFireIntent(bool firing, Vector3 origin, Vector3 forward)
    {
        if (!IsOwner || IsServer) return;
        FireIntentServerRpc(firing, origin, forward);
    }

    [ServerRpc]
    void FireIntentServerRpc(bool firing, Vector3 origin, Vector3 forward)
    {
        srvFiring = firing;
        srvOrigin = origin;
        srvForward = forward;
        srvStaleTimer = 0.25f;
    }

    /// <summary>Host spawns directly; a joined client asks the host to do it.</summary>
    void RequestThrow(Vector3 position, Vector3 velocity)
    {
        if (!IsOwner) return;

        if (IsServer)
        {
            var net = NetworkBootstrap.Instance;
            if (net != null) net.SpawnGrenade(position, velocity, OwnerClientId);
        }
        else ThrowGrenadeServerRpc(position, velocity);
    }

    [ServerRpc]
    void ThrowGrenadeServerRpc(Vector3 position, Vector3 velocity, ServerRpcParams rpc = default)
    {
        var net = NetworkBootstrap.Instance;
        if (net == null) return;
        net.SpawnGrenade(position, velocity, rpc.Receive.SenderClientId);
    }

    /// <summary>Server-side respawn used by the co-op restart.</summary>
    public void ServerResetForNewMatch(int index)
    {
        if (!IsServer) return;

        if (health != null)
        {
            health.ResetHealth();
            netHealth.Value = health.maxHealth;
        }

        var boot = ArenaBootstrap.Instance;
        if (boot != null) TeleportClientRpc(boot.PlayerSpawnPosition(index));
    }

    [ClientRpc]
    void TeleportClientRpc(Vector3 position)
    {
        // The owner drives its own transform, so only the owner may move it.
        if (!IsOwner) return;

        var cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        transform.position = position;
        if (cc != null) cc.enabled = true;

        if (health != null && !IsServer) health.ApplyReplicatedHealth(health.maxHealth);
        if (flamer != null) flamer.FillInstantly();
    }
}
