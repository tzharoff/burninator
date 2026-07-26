using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Replicates an egg. Eggs never move, so there is no NetworkTransform - only burn state and the
/// incubation length need to cross the wire.
///
/// The incubation clock itself runs locally on both machines from the same duration, which keeps
/// the pulse and the bar in step without streaming a timer 60 times a second.
/// </summary>
[RequireComponent(typeof(EggController))]
public class NetEgg : NetworkBehaviour
{
    readonly NetworkVariable<float> netIncubation =
        new NetworkVariable<float>(18f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    readonly NetworkVariable<float> netHeat01 =
        new NetworkVariable<float>(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    readonly NetworkVariable<float> netHealth01 =
        new NetworkVariable<float>(1f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    readonly NetworkVariable<bool> netBurning =
        new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    readonly NetworkVariable<bool> netFlamed =
        new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    EggController egg;
    float pushTimer;
    bool endedRemotely;

    const float PushInterval = 1f / 15f;   // 15Hz is plenty for a glow and a health bar

    void Awake() => egg = GetComponent<EggController>();

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            netIncubation.Value = egg.incubationDuration;
            egg.despawnHandler = ServerDespawn;
        }
        else
        {
            egg.netRemote = true;
            egg.incubationDuration = netIncubation.Value;
            netIncubation.OnValueChanged += (_, v) => egg.incubationDuration = v;

            // First replicated egg is the proof that host -> client spawning works at all.
            if (EggController.Active.Count <= 1)
                NetLog.Info("First egg received from the host - replication is working.");
        }
    }

    void Update()
    {
        if (IsServer)
        {
            pushTimer -= Time.deltaTime;
            if (pushTimer > 0f) return;
            pushTimer = PushInterval;

            netHeat01.Value = egg.RawHeat01;
            netHealth01.Value = egg.RawHealth01;
            netBurning.Value = egg.RawIsBurning;
            netFlamed.Value = egg.RawIsBeingFlamed;
        }
        else
        {
            egg.netHeat01 = netHeat01.Value;
            egg.netHealth01 = netHealth01.Value;
            egg.netBurning = netBurning.Value;
            egg.netBeingFlamed = netFlamed.Value;
        }
    }

    void ServerDespawn()
    {
        bool hatched = egg.State == EggController.EggState.Hatched;
        EndClientRpc(hatched);

        var no = GetComponent<NetworkObject>();
        if (no != null && no.IsSpawned) no.Despawn(true);
        else Destroy(gameObject);
    }

    [ClientRpc]
    void EndClientRpc(bool hatched)
    {
        if (IsServer) return;       // the host already played its own effects
        if (endedRemotely) return;
        endedRemotely = true;

        if (hatched) egg.PlayRemoteHatch();
        else egg.PlayRemoteDestruction();
    }

    public override void OnNetworkDespawn()
    {
        // Safety net: if the end RPC was lost, still show something rather than a silent vanish.
        if (!IsServer && !endedRemotely)
        {
            endedRemotely = true;
            egg.PlayRemoteDestruction();
        }
        EggController.Active.Remove(egg);
    }
}
