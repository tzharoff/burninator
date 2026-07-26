using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Replicates a thrown grenade. The host owns the physics; clients turn their Rigidbody kinematic
/// and let the server-authoritative NetworkTransform move it. Detonation damage happens once, on
/// the host; the blast VFX play on every machine via RPC.
/// </summary>
[RequireComponent(typeof(Grenade))]
public class NetGrenade : NetworkBehaviour
{
    Grenade grenade;
    bool detonatedRemotely;

    void Awake() => grenade = GetComponent<Grenade>();

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            grenade.despawnHandler = ServerDespawn;
        }
        else
        {
            // Client physics would fight the transform stream and cause jitter.
            var rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.detectCollisions = false;
            }
        }
    }

    /// <summary>Called by NetworkBootstrap immediately after Spawn, on the server only.</summary>
    public void ServerInitialise(Vector3 velocity, ulong throwerClientId)
    {
        if (!IsServer) return;

        Collider ignore = null;

        // Do not let the grenade bounce off the person who threw it.
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.ConnectedClients.TryGetValue(throwerClientId, out var client)
            && client.PlayerObject != null)
        {
            ignore = client.PlayerObject.GetComponent<Collider>();
        }

        grenade.Launch(velocity, ignore);
    }

    void ServerDespawn()
    {
        DetonatedClientRpc();

        var no = GetComponent<NetworkObject>();
        if (no != null && no.IsSpawned) no.Despawn(true);
        else Destroy(gameObject);
    }

    [ClientRpc]
    void DetonatedClientRpc()
    {
        if (IsServer) return;   // host already ran the real explosion
        if (detonatedRemotely) return;
        detonatedRemotely = true;
        grenade.PlayRemoteDetonation();
    }

    public override void OnNetworkDespawn()
    {
        if (!IsServer && !detonatedRemotely)
        {
            detonatedRemotely = true;
            grenade.PlayRemoteDetonation();
        }
    }
}
