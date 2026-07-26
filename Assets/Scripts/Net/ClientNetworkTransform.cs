using Unity.Netcode.Components;

/// <summary>
/// NetworkTransform where the OWNER is authoritative rather than the server.
/// Used on player rigs so your own movement is never rubber-banded by latency.
///
/// NGO requires a subclass for this - OnIsServerAuthoritative is the only supported way to flip it.
/// </summary>
[UnityEngine.DisallowMultipleComponent]
public class ClientNetworkTransform : NetworkTransform
{
    protected override bool OnIsServerAuthoritative() => false;
}
