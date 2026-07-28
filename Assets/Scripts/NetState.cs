using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The seam between gameplay and networking.
///
/// IMPORTANT: this file contains NO netcode types. Nothing outside Assets/Scripts/Net/ is allowed
/// to reference Unity.Netcode. That discipline is what makes the escape hatch real - delete the
/// Net folder and the project reverts to the working single-player prototype with no other edits.
///
/// The Net layer installs the two delegates below at startup. When nothing installs them,
/// <see cref="IsServer"/> is true and every system behaves exactly as it did offline.
/// </summary>
public static class NetState
{
    /// <summary>Set by the Net layer. Returns true when a host or client session is running.</summary>
    public static System.Func<bool> OnlineProvider;

    /// <summary>Set by the Net layer. Returns true when this process has authority.</summary>
    public static System.Func<bool> ServerProvider;

    /// <summary>
    /// True when this process is a dedicated server: no camera, no audio, no HUD, no cursor.
    ///
    /// Set by the Net layer before the arena builds. Gameplay code reads it to skip work that only
    /// makes sense in front of a human - it is deliberately NOT the same question as IsServer, which
    /// is also true for a host and for single player.
    /// </summary>
    public static bool Headless { get; set; }

    public static bool IsOnline => OnlineProvider != null && OnlineProvider();

    /// <summary>
    /// True offline (single player is trivially its own server) and true on the host.
    /// Gate all authoritative simulation on this.
    /// </summary>
    public static bool IsServer => !IsOnline || (ServerProvider != null && ServerProvider());

    /// <summary>True only on a joined client that is not the host.</summary>
    public static bool IsRemoteClient => IsOnline && !IsServer;

    // ---------------------------------------------------------------- players

    /// <summary>
    /// Every player rig currently alive, local or remote. Populated by ArenaBootstrap offline and
    /// by NetPlayer online, so creature targeting works identically in both modes.
    /// </summary>
    public static readonly List<Transform> Players = new List<Transform>();

    public static void RegisterPlayer(Transform t)
    {
        if (t != null && !Players.Contains(t)) Players.Add(t);
    }

    public static void UnregisterPlayer(Transform t) => Players.Remove(t);

    /// <summary>Nearest living player to a point, or null if there are none.</summary>
    public static Transform NearestPlayer(Vector3 from)
    {
        Transform best = null;
        float bestSqr = float.MaxValue;

        for (int i = Players.Count - 1; i >= 0; i--)
        {
            var p = Players[i];
            if (p == null) { Players.RemoveAt(i); continue; }

            // Skip players who are already down, so creatures move on to a live target.
            var h = p.GetComponent<PlayerHealth>();
            if (h != null && h.IsDead) continue;

            float d = (p.position - from).sqrMagnitude;
            if (d < bestSqr) { bestSqr = d; best = p; }
        }
        return best;
    }

    /// <summary>Called by ArenaBootstrap on every (re)build.</summary>
    public static void ClearPlayers() => Players.Clear();
}
