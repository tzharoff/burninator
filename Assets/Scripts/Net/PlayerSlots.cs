using System.Collections.Generic;

/// <summary>
/// Server-side allocation of player spawn slots.
///
/// Spawn positions used to be derived straight from OwnerClientId. That is fine for a host, where
/// the ids are 0 and 1, but wrong for a long-lived dedicated server: NGO hands out monotonically
/// increasing ids, so after enough reconnects a joining player would spawn far outside the arena.
///
/// Slots are handed out from the lowest free index and released on despawn, so a server that has
/// seen a hundred connections still only ever uses slots 0..MaxPlayers-1.
///
/// Server only. Clients never call this - they learn where they are from the teleport RPC that
/// follows their spawn.
/// </summary>
public static class PlayerSlots
{
    /// <summary>
    /// Ceiling on concurrent players.
    ///
    /// NOTE: this is not yet enforced at connect time. Admission belongs with connection approval,
    /// which is a later phase; for now an over-cap player is logged loudly and parked on slot 0 so
    /// the condition is visible in testing. The constant exists so approval has one source of truth
    /// to consult when it lands.
    /// </summary>
    public const int MaxPlayers = 4;

    static readonly Dictionary<ulong, int> assigned = new Dictionary<ulong, int>();

    public static int Count => assigned.Count;
    public static bool Full => assigned.Count >= MaxPlayers;

    /// <summary>
    /// The slot this client already holds, or the lowest free one. Returns -1 when every slot is
    /// taken. Calling twice for the same client is safe and returns the same slot.
    /// </summary>
    public static int Acquire(ulong clientId)
    {
        if (assigned.TryGetValue(clientId, out int existing)) return existing;

        for (int slot = 0; slot < MaxPlayers; slot++)
        {
            if (IsTaken(slot)) continue;
            assigned[clientId] = slot;
            return slot;
        }

        return -1;
    }

    /// <summary>Hand the slot back. Safe to call for a client that never held one.</summary>
    public static void Release(ulong clientId) => assigned.Remove(clientId);

    public static int SlotFor(ulong clientId) =>
        assigned.TryGetValue(clientId, out int slot) ? slot : -1;

    /// <summary>Drop every assignment. Used when the server empties out and resets.</summary>
    public static void Reset() => assigned.Clear();

    static bool IsTaken(int slot)
    {
        foreach (var pair in assigned)
            if (pair.Value == slot) return true;

        return false;
    }
}
