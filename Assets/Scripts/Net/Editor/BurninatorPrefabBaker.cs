using System.IO;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Bakes the network prefabs NGO needs.
///
/// The prototype builds everything procedurally at runtime, which is lovely for iteration but
/// incompatible with NGO - it matches objects across machines by a hash derived from a prefab
/// ASSET, so the asset has to exist on disk. This baker bridges the two: it creates tiny prefabs
/// carrying only the network components, and the existing runtime builders still grow all the
/// visuals in Awake on every machine.
///
/// Run:  Burninator > Bake Network Prefabs
/// </summary>
public static class BurninatorPrefabBaker
{
    [MenuItem("Burninator/Bake Network Prefabs", priority = 0)]
    public static void Bake()
    {
        EnsureFolders();

        BakePlayer();
        BakeEgg();
        BakeCreature();
        BakeGrenade();
        BakeGame();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[Burninator] Network prefabs baked into " + NetPaths.AssetFolder +
                  ". Press Play and choose Host or Join.");
        EditorUtility.DisplayDialog("Burninator",
            "Network prefabs baked.\n\nThey live in " + NetPaths.AssetFolder +
            "\n\nPress Play, then Host on one machine and Join on the other.", "Nice");
    }

    [MenuItem("Burninator/Check Multiplayer Setup", priority = 1)]
    public static void CheckSetup()
    {
        string[] required =
        {
            NetPaths.Player, NetPaths.Egg, NetPaths.Creature, NetPaths.Grenade, NetPaths.Game
        };

        string missing = "";
        foreach (var r in required)
            if (Resources.Load<GameObject>(r) == null) missing += "\n  - " + r;

        if (string.IsNullOrEmpty(missing))
            EditorUtility.DisplayDialog("Burninator", "All five network prefabs are present. You are good to go.", "OK");
        else
            EditorUtility.DisplayDialog("Burninator",
                "Missing network prefabs:" + missing + "\n\nRun Burninator > Bake Network Prefabs.", "OK");
    }

    // ---------------------------------------------------------------- individual prefabs

    static void BakePlayer()
    {
        var go = new GameObject("NetPlayer");
        go.AddComponent<NetworkObject>();

        // Owner-authoritative so your own movement is never rubber-banded by latency.
        var nt = go.AddComponent<ClientNetworkTransform>();
        nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
        nt.Interpolate = true;

        go.AddComponent<NetPlayer>();

        Save(go, "NetPlayer");
    }

    static void BakeEgg()
    {
        var go = new GameObject("NetEgg");
        go.AddComponent<NetworkObject>();

        // Eggs never move, so no NetworkTransform - only burn state crosses the wire.
        go.AddComponent<EggController>();
        go.AddComponent<NetEgg>();

        Save(go, "NetEgg");
    }

    static void BakeCreature()
    {
        var go = new GameObject("NetCreature");
        go.AddComponent<NetworkObject>();

        var nt = go.AddComponent<NetworkTransform>();   // server authoritative
        nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
        nt.Interpolate = true;

        go.AddComponent<CreatureController>();
        go.AddComponent<NetCreature>();

        Save(go, "NetCreature");
    }

    static void BakeGrenade()
    {
        var go = new GameObject("NetGrenade");
        go.AddComponent<NetworkObject>();

        var nt = go.AddComponent<NetworkTransform>();   // host owns the physics
        nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
        nt.Interpolate = true;

        go.AddComponent<Grenade>();
        go.AddComponent<NetGrenade>();

        Save(go, "NetGrenade");
    }

    static void BakeGame()
    {
        var go = new GameObject("NetGame");
        go.AddComponent<NetworkObject>();
        go.AddComponent<NetGame>();

        Save(go, "NetGame");
    }

    // ---------------------------------------------------------------- helpers

    static void EnsureFolders()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");

        if (!AssetDatabase.IsValidFolder(NetPaths.AssetFolder))
            AssetDatabase.CreateFolder("Assets/Resources", "BurninatorNet");
    }

    static void Save(GameObject go, string name)
    {
        string path = Path.Combine(NetPaths.AssetFolder, name + ".prefab").Replace('\\', '/');
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
    }
}
