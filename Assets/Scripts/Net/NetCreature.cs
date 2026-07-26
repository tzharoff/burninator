using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Replicates a creature. Unlike eggs these move, so the prefab also carries a server-authoritative
/// NetworkTransform. Clients disable the CharacterController entirely and let the transform stream
/// drive them - two movement sources fighting each other is the classic way to get jitter.
/// </summary>
[RequireComponent(typeof(CreatureController))]
public class NetCreature : NetworkBehaviour
{
    readonly NetworkVariable<float> netHeat01 =
        new NetworkVariable<float>(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    readonly NetworkVariable<float> netHealth01 =
        new NetworkVariable<float>(1f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    readonly NetworkVariable<bool> netBurning =
        new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    readonly NetworkVariable<bool> netFlamed =
        new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    CreatureController creature;
    float pushTimer;
    bool diedRemotely;

    const float PushInterval = 1f / 15f;

    void Awake() => creature = GetComponent<CreatureController>();

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            creature.despawnHandler = ServerDespawn;
        }
        else
        {
            creature.netRemote = true;

            // NetworkTransform owns this object's position on clients.
            var cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
        }
    }

    void Update()
    {
        if (IsServer)
        {
            pushTimer -= Time.deltaTime;
            if (pushTimer > 0f) return;
            pushTimer = PushInterval;

            netHeat01.Value = creature.RawHeat01;
            netHealth01.Value = creature.RawHealth01;
            netBurning.Value = creature.RawIsBurning;
            netFlamed.Value = creature.RawIsBeingFlamed;
        }
        else
        {
            creature.netHeat01 = netHeat01.Value;
            creature.netHealth01 = netHealth01.Value;
            creature.netBurning = netBurning.Value;
            creature.netBeingFlamed = netFlamed.Value;
        }
    }

    void ServerDespawn()
    {
        DiedClientRpc();

        var no = GetComponent<NetworkObject>();
        if (no != null && no.IsSpawned) no.Despawn(true);
        else Destroy(gameObject);
    }

    [ClientRpc]
    void DiedClientRpc()
    {
        if (IsServer) return;
        if (diedRemotely) return;
        diedRemotely = true;
        creature.PlayRemoteDeath();
    }

    public override void OnNetworkDespawn()
    {
        if (!IsServer && !diedRemotely)
        {
            diedRemotely = true;
            creature.PlayRemoteDeath();
        }
        CreatureController.Active.Remove(creature);
    }
}
