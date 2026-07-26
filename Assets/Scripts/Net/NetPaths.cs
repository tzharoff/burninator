/// <summary>
/// Where the baked network prefabs live. They go under Resources so BOTH the host and a joined
/// client can load the identical asset at runtime without any scene references - NGO matches
/// prefabs by a hash derived from the asset, so both sides must load the same file.
/// </summary>
public static class NetPaths
{
    public const string ResourceFolder = "BurninatorNet/";

    public const string Player = ResourceFolder + "NetPlayer";
    public const string Egg = ResourceFolder + "NetEgg";
    public const string Creature = ResourceFolder + "NetCreature";
    public const string Grenade = ResourceFolder + "NetGrenade";

    /// <summary>Match-state replicator. The host spawns exactly one.</summary>
    public const string Game = ResourceFolder + "NetGame";

    /// <summary>Project-relative folder the baker writes into.</summary>
    public const string AssetFolder = "Assets/Resources/BurninatorNet";
}
