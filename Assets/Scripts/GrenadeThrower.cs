using UnityEngine;

/// <summary>
/// Throws frag grenades. Ammo is the fuel tank, so every grenade is spent flamethrower time -
/// that trade is the whole point of the feature.
/// </summary>
public class GrenadeThrower : MonoBehaviour
{
    [Header("Cost")]
    [Tooltip("Fuel spent per throw. At 100 capacity and 12/s burn, 25 fuel is about 2 seconds of flame.")]
    public float fuelCostPerThrow = 25f;

    [Tooltip("Seconds between throws.")]
    public float throwCooldown = 0.7f;

    [Header("Throw")]
    [Tooltip("Launch speed in metres per second.")]
    public float throwSpeed = 13f;

    [Tooltip("Extra upward velocity added to the throw, for a lobbing arc.")]
    public float throwArc = 2.6f;

    [Tooltip("How far in front of the camera the grenade spawns.")]
    public float spawnOffset = 0.6f;

    [Header("Grenade")]
    public float fuseTime = 1.6f;
    public float blastRadius = 5f;
    public float blastDamage = 120f;
    [Range(0f, 1f)] public float edgeDamageFraction = 0.25f;
    [Tooltip("Grenades hurt players, including you. Turn off if friendly fire ruins the co-op mood.")]
    public bool damagesPlayers = true;
    [Range(0f, 1f)] public float playerDamageMultiplier = 0.6f;

    // --- wired up by ArenaBootstrap ---
    [HideInInspector] public Transform throwOrigin;
    [HideInInspector] public FlamethrowerController flamethrower;
    [HideInInspector] public SimpleCameraShake shake;
    [HideInInspector] public Collider ownerCollider;

    float cooldown;

    public float CooldownFraction => Mathf.Clamp01(1f - cooldown / Mathf.Max(0.01f, throwCooldown));
    public bool HasFuelForThrow => flamethrower != null && flamethrower.Fuel >= fuelCostPerThrow;
    public bool CanThrow => cooldown <= 0f && HasFuelForThrow;

    void Update()
    {
        cooldown -= Time.deltaTime;

        bool allowed = FirstPersonController.CursorLocked
                       && (GameManager.Instance == null || GameManager.Instance.AcceptsGameplayInput);

        if (allowed && Input.GetMouseButtonDown(1))
            TryThrow();
    }

    public bool TryThrow()
    {
        if (cooldown > 0f) return false;
        if (flamethrower == null || !flamethrower.TryConsumeFuel(fuelCostPerThrow))
        {
            ProtoAudio.Play2D(ProtoAudio.Sputter, 0.4f, 1.4f);
            cooldown = 0.25f;
            return false;
        }

        cooldown = throwCooldown;

        Transform o = throwOrigin != null ? throwOrigin : transform;
        Vector3 pos = o.position + o.forward * spawnOffset;
        Vector3 vel = o.forward * throwSpeed + Vector3.up * throwArc;

        SpawnGrenade(pos, vel);

        if (shake != null) shake.Kick(0.18f);
        return true;
    }

    /// <summary>
    /// Installed by the Net layer on the locally owned thrower. When set, the grenade is created
    /// through the network layer (spawned by the host) instead of as a plain local object.
    /// </summary>
    [HideInInspector] public System.Action<Vector3, Vector3> networkThrowHandler;

    /// <summary>Split out so the networked path can override where the grenade actually comes from.</summary>
    public Grenade SpawnGrenade(Vector3 position, Vector3 velocity)
    {
        if (networkThrowHandler != null)
        {
            networkThrowHandler(position, velocity);
            return null;   // the real grenade arrives as a spawned network object
        }

        var go = new GameObject("Grenade");
        if (ProtoArt.DetachedRoot != null) go.transform.SetParent(ProtoArt.DetachedRoot, false);
        go.transform.position = position;

        var g = go.AddComponent<Grenade>();
        g.fuseTime = fuseTime;
        g.blastRadius = blastRadius;
        g.blastDamage = blastDamage;
        g.edgeDamageFraction = edgeDamageFraction;
        g.damagesPlayers = damagesPlayers;
        g.playerDamageMultiplier = playerDamageMultiplier;

        g.Launch(velocity, ownerCollider);
        return g;
    }
}
