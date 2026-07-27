using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shared heat/ignition/burn model for anything the flamethrower can cook.
/// Eggs and creatures both derive from this so the flamethrower only knows about one type.
///
/// The model has three stages:
///   1. HEAT     - flame contact accumulates "heat" (measured in seconds of exposure).
///                 Heat bleeds away when contact stops, so glancing sweeps do not build up.
///   2. IGNITION - once heat crosses the threshold the target catches fire (the payoff moment).
///   3. BURN     - ignited targets take damage-over-time for a while even with no flame on them.
/// </summary>
public abstract class Burnable : MonoBehaviour
{
    [Header("Burn Model")]
    [Tooltip("Total damage the target can absorb before it dies.")]
    public float maxHealth = 100f;

    [Tooltip("Seconds of direct flame contact required before the target ignites.")]
    public float heatToIgnite = 1f;

    [Tooltip("How fast accumulated heat bleeds off once the flame leaves the target (heat-seconds per second).")]
    public float heatDecayPerSecond = 0.7f;

    [Tooltip("How long the target keeps burning after ignition, with no further flame contact.")]
    public float burnDuration = 2f;

    [Tooltip("Damage per second applied while burning. Stacks on top of direct flame damage.")]
    public float burnDamagePerSecond = 20f;

    protected float health;
    protected float heat;
    protected float burnTimer;
    protected float lastFlameTime = -999f;
    bool dead;

    /// <summary>Every live Burnable in the scene. Used by debug tools and cleanup logic.</summary>
    public static readonly List<Burnable> All = new List<Burnable>();

    public bool IsDead => dead;
    public virtual bool IsBurning => burnTimer > 0f;
    public virtual bool IsBeingFlamed => Time.time - lastFlameTime < 0.12f;

    /// <summary>Raw values, for the network layer to replicate. Server-side only.</summary>
    public bool RawIsBurning => burnTimer > 0f;
    public bool RawIsBeingFlamed => Time.time - lastFlameTime < 0.12f;
    // Virtual so networked subclasses can return replicated values on remote clients while the
    // server keeps returning its own simulation. Everything visual reads these, not the raw fields.
    public virtual float Health01 => Mathf.Clamp01(health / Mathf.Max(0.01f, maxHealth));
    public virtual float Heat01 => Mathf.Clamp01(heat / Mathf.Max(0.01f, heatToIgnite));

    /// <summary>
    /// True when this process owns the simulation for this object. Offline that is always true,
    /// so single-player behaviour is completely unchanged.
    /// </summary>
    protected bool HasAuthority => NetState.IsServer;

    /// <summary>Raw values, for the network layer to replicate. Server-side only.</summary>
    public float RawHealth01 => Mathf.Clamp01(health / Mathf.Max(0.01f, maxHealth));
    public float RawHeat01 => Mathf.Clamp01(heat / Mathf.Max(0.01f, heatToIgnite));

    /// <summary>Point the flamethrower aims its line-of-sight check at.</summary>
    public virtual Vector3 AimPoint => transform.position;
    protected virtual float IncomingDamageMultiplier => 1f;

    protected virtual void Awake()
    {
        health = maxHealth;
    }

    protected virtual void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    protected virtual void OnDisable() { All.Remove(this); }

    /// <summary>
    /// Called every frame the flamethrower cone is on this target. Authority only - online, the
    /// server runs the cone test for every player and calls this; clients never do.
    /// </summary>
    public void ApplyFlame(float damagePerSecond, float dt)
    {
        if (dead || !HasAuthority) return;

        lastFlameTime = Time.time;
        heat += dt;

        // Direct flame damage.
        health -= damagePerSecond * dt * IncomingDamageMultiplier;

        if (!IsBurning && heat >= heatToIgnite)
            DoIgnite();

        OnFlameHit();

        if (health <= 0f) Kill();
    }

    /// <summary>Instant damage from a non-flame source (unused by default, handy for debug).</summary>
    public void ApplyDamage(float amount)
    {
        if (dead || !HasAuthority) return;
        health -= amount * IncomingDamageMultiplier;
        if (health <= 0f) Kill();
    }

    protected virtual void Update()
    {
        float dt = Time.deltaTime;
        if (dead) return;

        // Only the authority simulates heat, burning and death. Remote clients skip straight to
        // BurnableUpdate so all the cosmetic work (pulse, glow, char, particles) still runs there,
        // driven by replicated values instead of local state.
        if (HasAuthority)
        {
            if (!RawIsBeingFlamed && heat > 0f)
                heat = Mathf.Max(0f, heat - heatDecayPerSecond * dt);

            if (burnTimer > 0f)
            {
                burnTimer -= dt;
                health -= burnDamagePerSecond * dt * IncomingDamageMultiplier;
                if (burnTimer <= 0f) OnBurnedOut();
                if (health <= 0f) { Kill(); return; }
            }
        }

        BurnableUpdate(dt);
    }

    void DoIgnite()
    {
        burnTimer = burnDuration;
        OnIgnite();
    }

    /// <summary>Refresh the burn timer (called by subclasses if they want re-ignition to extend it).</summary>
    protected void RefreshBurn() { if (IsBurning) burnTimer = burnDuration; }

    public void Kill()
    {
        if (dead) return;
        dead = true;
        OnDeath();
    }

    // Hooks for subclasses.
    protected virtual void BurnableUpdate(float dt) { }
    protected virtual void OnFlameHit() { }
    protected virtual void OnIgnite() { }
    protected virtual void OnBurnedOut() { }
    protected abstract void OnDeath();
}
