using UnityEngine;

public class PlayerHealth : MonoBehaviour
{
    [Header("Player")]
    [Tooltip("Starting and maximum health.")]
    public float maxHealth = 100f;

    [Tooltip("Seconds of immunity after taking a hit. Stops a pack from instantly deleting the player.")]
    public float invulnerabilityTime = 0.35f;

    [Tooltip("Camera punch strength when hit (0..1).")]
    [Range(0f, 1f)] public float damageKick = 0.7f;

    [HideInInspector] public SimpleCameraShake shake;

    public float Health { get; private set; }
    public float Health01 => Mathf.Clamp01(Health / Mathf.Max(0.01f, maxHealth));
    public float DamageFlash { get; private set; }
    public bool IsDead { get; private set; }

    float invulnTimer;

    // Initialised in Start, not Awake: ArenaBootstrap sets maxHealth after AddComponent.
    void Start() => Health = maxHealth;

    void Update()
    {
        invulnTimer -= Time.deltaTime;
        DamageFlash = Mathf.Max(0f, DamageFlash - Time.deltaTime * 1.8f);
    }

    /// <summary>
    /// Set by the Net layer on player rigs this process does not have authority over.
    /// When true, health arrives via replication and local damage calls are ignored.
    /// </summary>
    [HideInInspector] public bool netRemote;

    /// <summary>False for player rigs driven by someone else's machine. Gates local-only feedback.</summary>
    [HideInInspector] public bool isLocalPlayer = true;

    /// <summary>Push replicated health in. Plays local hit feedback when it drops.</summary>
    public void ApplyReplicatedHealth(float newHealth)
    {
        // Same rule TakeDamage already follows: feedback belongs to the player sitting at THIS
        // machine. This path runs for every replicated player, the buddy's avatar included, so
        // without the gate you hear a full-volume hurt sound and eat a camera kick every time
        // someone else gets bitten. The health value itself still applies to everyone - that is
        // the replication - only the noise and the shake are owner-only.
        if (newHealth < Health - 0.01f && isLocalPlayer)
        {
            DamageFlash = 1f;
            ProtoAudio.Play2D(ProtoAudio.Hurt, 0.55f, Random.Range(0.9f, 1.1f));
            if (shake != null) shake.Kick(damageKick);
        }

        Health = Mathf.Max(0f, newHealth);
        IsDead = Health <= 0f;
    }

    /// <summary>Server-side respawn, used by the online soft reset.</summary>
    public void ResetHealth()
    {
        Health = maxHealth;
        IsDead = false;
        DamageFlash = 0f;
        invulnTimer = 0f;
    }

    public void TakeDamage(float amount, Vector3 sourcePosition)
    {
        // Online, only the authority may reduce health; everyone else waits for replication.
        if (netRemote || !NetState.IsServer) return;
        if (IsDead || invulnTimer > 0f) return;

        invulnTimer = invulnerabilityTime;
        Health = Mathf.Max(0f, Health - amount);
        DamageFlash = 1f;

        // Only make noise and shake the camera for the player actually sitting at this machine.
        // Without this the host hears a hit every time the remote player gets bitten.
        if (isLocalPlayer)
        {
            ProtoAudio.Play2D(ProtoAudio.Hurt, 0.55f, Random.Range(0.9f, 1.1f));
            if (shake != null) shake.Kick(damageKick);
        }

        if (Health <= 0f)
        {
            IsDead = true;
            if (GameManager.Instance != null) GameManager.Instance.NotifyPlayerDied();
        }
    }

    public void Heal(float amount) => Health = Mathf.Min(maxHealth, Health + amount);
}
