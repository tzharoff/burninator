using UnityEngine;

/// <summary>
/// Throwaway testing hotkeys. Delete this file and the one line that adds it in
/// ArenaBootstrap.BuildPlayer to remove all of it.
/// </summary>
public class DebugTools : MonoBehaviour
{
    [Header("Debug Keys")]
    public bool enableDebugKeys = true;
    public KeyCode spawnEggKey = KeyCode.F1;
    public KeyCode hatchNearestKey = KeyCode.F2;
    public KeyCode refillFuelKey = KeyCode.F3;
    public KeyCode killCreaturesKey = KeyCode.F4;
    public KeyCode toggleSpawningKey = KeyCode.F5;

    [Tooltip("Distance in front of the player at which F1 drops a test egg.")]
    public float testEggDistance = 4f;

    [HideInInspector] public Transform player;
    [HideInInspector] public EggSpawner spawner;
    [HideInInspector] public FlamethrowerController flamethrower;

    void Update()
    {
        if (!enableDebugKeys) return;

        if (Input.GetKeyDown(spawnEggKey)) SpawnTestEgg();
        if (Input.GetKeyDown(hatchNearestKey)) HatchNearest();
        if (Input.GetKeyDown(refillFuelKey) && flamethrower != null) flamethrower.FillInstantly();
        if (Input.GetKeyDown(killCreaturesKey)) KillAllCreatures();
        if (Input.GetKeyDown(toggleSpawningKey) && spawner != null)
            spawner.spawningEnabled = !spawner.spawningEnabled;
    }

    void SpawnTestEgg()
    {
        if (spawner == null || player == null) return;

        Vector3 fwd = player.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();

        Vector3 p = player.position + fwd * testEggDistance;
        if (Physics.Raycast(p + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore))
            p = hit.point;
        else
            p.y = 0f;

        spawner.SpawnEggAt(p);
    }

    void HatchNearest()
    {
        if (player == null) return;
        EggController best = null;
        float bestD = float.MaxValue;
        for (int i = 0; i < EggController.Active.Count; i++)
        {
            var e = EggController.Active[i];
            if (e == null) continue;
            float d = (e.transform.position - player.position).sqrMagnitude;
            if (d < bestD) { bestD = d; best = e; }
        }
        if (best != null) best.ForceHatch();
    }

    void KillAllCreatures()
    {
        for (int i = CreatureController.Active.Count - 1; i >= 0; i--)
        {
            var c = CreatureController.Active[i];
            if (c != null) c.Kill();
        }
    }
}
