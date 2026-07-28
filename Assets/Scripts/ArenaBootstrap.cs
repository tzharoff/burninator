using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds the entire prototype at runtime: arena, lighting, player rig, flamethrower,
/// spawner, fuel station and HUD. Nothing needs to be wired by hand in the editor.
///
/// THIS COMPONENT IS THE TUNING PANEL. Select the "Burninator Bootstrap" object in the
/// scene and change values here; they are pushed into the spawned components on Play.
/// (For live tweaking during a session, select the spawned object in the Hierarchy instead -
/// those changes are lost when you stop, which is what you want while feeling things out.)
/// </summary>
[DisallowMultipleComponent]
public class ArenaBootstrap : MonoBehaviour
{
    // ---------------------------------------------------------------- FLAMETHROWER
    [Header("FLAMETHROWER - shape")]
    [Tooltip("How far the flame reaches, in metres.")]
    public float flameRange = 6f;
    [Tooltip("Half-angle of the flame cone in degrees. Wider = easier cluster sweeps.")]
    public float flameConeAngle = 25f;

    [Header("FLAMETHROWER - damage")]
    [Tooltip("Damage per second to anything inside the cone.")]
    public float flameDamagePerSecond = 40f;
    [Tooltip("Damage multiplier at the edge of the cone.")]
    [Range(0.1f, 1f)] public float flameEdgeMultiplier = 0.6f;
    [Tooltip("Damage multiplier at maximum range.")]
    [Range(0.1f, 1f)] public float flameRangeMultiplier = 0.7f;

    [Header("FLAMETHROWER - fuel")]
    [Tooltip("Fuel tank size.")]
    public float fuelCapacity = 100f;
    [Tooltip("Fuel per second of firing. capacity / this = seconds of continuous fire.")]
    public float fuelPerSecond = 12f;
    [Tooltip("Seconds standing in the station to go empty -> full.")]
    public float refillDuration = 2f;

    // ---------------------------------------------------------------- GRENADES
    [Header("GRENADES")]
    [Tooltip("Fuel spent per grenade. Ammo IS the fuel tank, so a throw costs flamethrower time.")]
    public float grenadeFuelCost = 25f;
    [Tooltip("Seconds between throws.")]
    public float grenadeCooldown = 0.7f;
    [Tooltip("Seconds from throw to detonation.")]
    public float grenadeFuseTime = 1.6f;
    [Tooltip("Blast radius in metres.")]
    public float grenadeBlastRadius = 5f;
    [Tooltip("Damage at blast centre. Eggs have 100 health, so a centred hit kills outright.")]
    public float grenadeBlastDamage = 120f;
    [Tooltip("Fraction of blast damage still applied at the edge of the radius.")]
    [Range(0f, 1f)] public float grenadeEdgeDamageFraction = 0.25f;
    [Tooltip("Launch speed in metres per second.")]
    public float grenadeThrowSpeed = 13f;
    [Tooltip("Extra upward velocity for the lobbing arc.")]
    public float grenadeThrowArc = 2.6f;
    [Tooltip("Grenades hurt players, including the thrower. This is what makes blast radius a decision.")]
    public bool grenadesDamagePlayers = true;
    [Tooltip("Damage multiplier applied to players rather than eggs and creatures.")]
    [Range(0f, 1f)] public float grenadePlayerDamageMultiplier = 0.6f;

    [Header("FLAMETHROWER - feel")]
    [Range(0f, 1f)] public float fireRumble = 0.45f;
    [Range(0f, 1f)] public float igniteKick = 0.35f;
    public float weaponRecoil = 0.045f;

    // ---------------------------------------------------------------- EGGS
    [Header("EGGS - burn model")]
    [Tooltip("Egg health. 100hp vs 40dps = ~2.5s of direct flame.")]
    public float eggHealth = 100f;
    [Tooltip("Seconds of continuous flame before an egg ignites.")]
    public float eggIgniteSeconds = 1f;
    [Tooltip("Seconds an ignited egg keeps burning with no further flame.")]
    public float eggBurnDuration = 2f;
    [Tooltip("Damage per second while burning.")]
    public float eggBurnDamagePerSecond = 20f;
    [Tooltip("Burning an egg pauses its incubation clock.")]
    public bool burningPausesIncubation = true;

    [Header("EGGS - population and pacing")]
    [Tooltip("Eggs present when the match starts.")]
    public int initialEggCount = 6;
    [Tooltip("Hard cap on simultaneously active eggs.")]
    public int maxActiveEggs = 12;
    [Tooltip("How many of the starting eggs are forced into one tight cluster so the player meets " +
             "the multi-egg sweep opportunity immediately. 0 = fully random placement.")]
    public int initialClusterSeed = 3;
    [Tooltip("Seconds between new eggs at match start.")]
    public float eggSpawnInterval = 7f;
    [Tooltip("Seconds between new eggs at match end. Escalation lerps between the two.")]
    public float eggSpawnIntervalFinal = 3.2f;
    [Tooltip("Shortest incubation at match start.")]
    public float incubationMin = 12f;
    [Tooltip("Longest incubation at match start.")]
    public float incubationMax = 25f;
    [Tooltip("Incubation times are multiplied by this by the end of the match.")]
    [Range(0.25f, 1f)] public float incubationEndScale = 0.6f;
    [Tooltip("New eggs never spawn closer than this to the player.")]
    public float minSpawnDistanceFromPlayer = 7f;

    // ---------------------------------------------------------------- CREATURES
    [Header("CREATURES")]
    public float creatureHealth = 50f;
    public float creatureSpeed = 3.5f;
    public float creatureAttackRange = 1.25f;
    public float creatureDamage = 10f;
    public float creatureAttackInterval = 1f;
    [Tooltip("Seconds of flame before a creature ignites.")]
    public float creatureIgniteSeconds = 0.7f;
    public float creatureBurnDuration = 2f;
    public float creatureBurnDamagePerSecond = 20f;
    [Tooltip("Speed multiplier while a creature is on fire.")]
    [Range(0.1f, 1f)] public float creatureBurningSpeedMultiplier = 0.55f;

    [Header("CREATURE MODELS (optional)")]
    [Tooltip("Mesh for the Drone. Drag Assets/Models/spooder.fbx here. Leave empty to keep the " +
             "primitive silhouette. Skitterer and Tank still use primitives either way.")]
    public GameObject droneModel;

    [Tooltip("Uniform scale for droneModel. The primitive drone is roughly 1 unit tall and its " +
             "collider is tuned to that, so start here if the mesh comes in the wrong size.")]
    public float droneModelScale = 1f;

    [Tooltip("Euler rotation offset for droneModel, in degrees. Y is yaw - use it when the mesh " +
             "faces the wrong way on the floor. A face-down or on-its-back mesh needs X instead: " +
             "Blender is Z-up and Unity is Y-up, so an FBX exported from Blender typically wants " +
             "X = -90. Z is roll.")]
    public Vector3 droneModelRotation;

    // ---------------------------------------------------------------- PLAYER
    [Header("PLAYER")]
    public float playerHealth = 100f;
    public float playerWalkSpeed = 4.5f;
    public float playerSprintSpeed = 7.2f;
    public float mouseSensitivity = 2.2f;
    [Tooltip("Set to 0 to remove jumping.")]
    public float jumpHeight = 1.0f;

    // ---------------------------------------------------------------- MATCH
    [Header("MATCH")]
    [Tooltip("Seconds of containment the player must survive.")]
    public float matchDuration = 90f;
    [Tooltip("After the timer expires, every remaining egg and creature must also be cleared.")]
    public bool requireCleanupToWin = true;
    [Tooltip("How many containment zones must be cleared to win the run.")]
    [Range(1, 10)] public int totalZones = 3;

    // ---------------------------------------------------------------- ARENA
    [Header("ARENA")]
    [Tooltip("Half-extent of the square arena in metres. 20 gives a 40x40 room.")]
    public float arenaHalfSize = 20f;
    public float wallHeight = 6f;
    [Tooltip("Position of the single fuel refill station.")]
    public Vector2 fuelStationXZ = new Vector2(11f, 9f);
    public float fuelStationRadius = 2.2f;
    [Tooltip("Where the player starts, in XZ.")]
    public Vector2 playerSpawnXZ = new Vector2(0f, -15f);

    [Header("ARENA - debug")]
    [Tooltip("Show the debug hotkey reminder on the HUD.")]
    public bool showDebugHints = true;
    [Tooltip("Enable F1-F5 testing hotkeys.")]
    public bool enableDebugKeys = true;
    [Tooltip("Draw flame cone / spawn point gizmos in the Scene view.")]
    public bool drawGizmos = true;

    // ---------------------------------------------------------------- runtime
    public static ArenaBootstrap Instance { get; private set; }
    static bool autoCreateIfMissing = true;

    GameObject root;
    bool rebuilding;

    public Transform PlayerTransform { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoBoot()
    {
        if (!autoCreateIfMissing) return;
        if (Instance != null) return;
        if (FindFirstObjectByType<ArenaBootstrap>() != null) return;

        // Safety net: the prototype will build itself in any scene, even an empty one.
        var go = new GameObject("Burninator Bootstrap (auto-created)");
        go.AddComponent<ArenaBootstrap>();
    }

    void Awake()
    {
        Instance = this;

        // Offline this is false and we build immediately, exactly as before.
        if (DeferBuild)
        {
            if (!NetState.Headless) FirstPersonController.LockCursor(false);
            return;
        }
        Build();
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    /// <summary>
    /// Build immediately if nothing has been built yet. Used by the Net layer, which must have a
    /// live arena (and a live ProtoArt.DetachedRoot) BEFORE NGO spawns the first player object.
    /// </summary>
    public void EnsureBuilt()
    {
        if (root == null) Build();
    }

    public void Rebuild()
    {
        if (rebuilding) return;
        StartCoroutine(RebuildRoutine());
    }

    IEnumerator RebuildRoutine()
    {
        rebuilding = true;
        Time.timeScale = 1f;

        if (root != null) Destroy(root);
        EggController.Active.Clear();
        CreatureController.Active.Clear();
        Burnable.All.Clear();

        yield return null;      // let the destruction actually happen
        Build();
        rebuilding = false;
    }

    // =================================================================== BUILD

    // Handles the Net layer needs. Populated by Build().
    public GameManager Game { get; private set; }
    public EggSpawner Spawner { get; private set; }
    public PrototypeHUD Hud { get; private set; }
    public FuelStation Station { get; private set; }
    public Transform RuntimeRoot => root != null ? root.transform : null;

    /// <summary>
    /// Set by the Net layer before the arena builds. Online the local player is a spawned
    /// network object, so the bootstrap must not create one itself.
    /// </summary>
    public static bool SuppressLocalPlayer;

    /// <summary>
    /// Set by the Net layer before the scene loads. Holds the arena back until the player has
    /// chosen host / join / single player, so we do not build a world we are about to throw away.
    /// </summary>
    public static bool DeferBuild;

    /// <summary>Fires after every Build/Rebuild so the Net layer can re-attach itself.</summary>
    public static event System.Action OnArenaBuilt;

    void Build()
    {
        EggController.Active.Clear();
        CreatureController.Active.Clear();
        Burnable.All.Clear();
        NetState.ClearPlayers();

        root = new GameObject("_Burninator_Runtime");
        root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        var debris = new GameObject("_Debris");
        debris.transform.SetParent(root.transform, false);
        ProtoArt.DetachedRoot = debris.transform;

        // A dedicated server still needs the arena geometry - creatures path around it and the
        // flame cone raycasts against it - but nothing that exists purely to be looked at.
        if (!NetState.Headless) ConfigureRendering();
        BuildArena(root.transform);
        if (!NetState.Headless) BuildLighting(root.transform);

        var game = root.AddComponent<GameManager>();
        game.matchDuration = matchDuration;
        game.requireCleanupToWin = requireCleanupToWin;
        game.TotalZones = totalZones;
        game.runtimeRoot = root.transform;

        Game = game;

        var station = BuildFuelStation(root.transform);
        Station = station;

        var spawner = BuildSpawner(root.transform, null);
        Spawner = spawner;

        game.spawner = spawner;
        game.creatureFactory = SpawnCreature;
        game.creatureVariantFactory = SpawnCreatureVariant;

        // No HUD on a dedicated server: there is no screen to draw on, and its OnGUI would run
        // every frame for nobody. Everything that reads Hud already null-checks it.
        if (!NetState.Headless)
        {
            var hudGo = new GameObject("PrototypeHUD");
            hudGo.transform.SetParent(root.transform, false);
            var hud = hudGo.AddComponent<PrototypeHUD>();
            hud.game = game;
            hud.showDebugHints = showDebugHints;
            Hud = hud;
        }

        // Online, the local player arrives as a spawned network object instead, and NetPlayer
        // calls AttachLocalPlayer once it exists.
        if (!SuppressLocalPlayer)
        {
            var playerGo = new GameObject("Player");
            playerGo.transform.SetParent(root.transform, false);
            playerGo.transform.position = PlayerSpawnPosition(0);
            playerGo.transform.rotation = Quaternion.identity;

            BuildLocalPlayerRig(playerGo, out FlamethrowerController flamer,
                                out PlayerHealth health, out DebugTools debug);
            debug.spawner = spawner;
            AttachLocalPlayer(playerGo.transform, flamer, health);
        }

        // Only grab the mouse when there is actually a local player to control. Online the rig
        // arrives later via NetPlayer, and locking here would steal the cursor while the join
        // screen is still up - making Cancel unclickable and looking exactly like a hang.
        if (!SuppressLocalPlayer) FirstPersonController.LockCursor(true);

        OnArenaBuilt?.Invoke();
    }

    /// <summary>
    /// Point the fuel station, HUD, GameManager and debug tools at whichever rig is the local
    /// player. Called inline offline, and by NetPlayer once the owned network player spawns.
    /// </summary>
    public void AttachLocalPlayer(Transform player, FlamethrowerController flamer, PlayerHealth health)
    {
        PlayerTransform = player;

        if (Station != null)
        {
            Station.player = player;
            Station.flamethrower = flamer;
        }

        if (Game != null)
        {
            Game.flamethrower = flamer;
            Game.playerHealth = health;
        }

        if (Hud != null)
        {
            Hud.playerHealth = health;
            Hud.flamethrower = flamer;
            Hud.grenades = player != null ? player.GetComponent<GrenadeThrower>() : null;
        }

        var debug = player != null ? player.GetComponent<DebugTools>() : null;
        if (debug != null) debug.spawner = Spawner;
    }

    void ConfigureRendering()
    {
        // Pin everything the look depends on rather than inheriting it from whichever quality
        // level happens to be active. Switching build target silently changes that level - a round
        // trip through another platform left the arena rendering wrong with nothing in the project
        // actually altered - so the arena states its requirements instead of assuming them.
        QualitySettings.pixelLightCount = 12;
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowDistance = 150f;

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.085f, 0.095f, 0.11f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.022f;
        RenderSettings.fogColor = new Color(0.035f, 0.04f, 0.05f);
        RenderSettings.skybox = null;
    }

    // ------------------------------------------------------------- arena shell

    void BuildArena(Transform parent)
    {
        var arena = new GameObject("Arena");
        arena.transform.SetParent(parent, false);

        float h = arenaHalfSize;
        var floorMat = ProtoArt.Lit(new Color(0.115f, 0.12f, 0.13f), 0.08f);
        var wallMat = ProtoArt.Lit(new Color(0.085f, 0.088f, 0.098f), 0.05f);
        var crateMat = ProtoArt.Lit(new Color(0.19f, 0.185f, 0.17f), 0.1f);
        var rustMat = ProtoArt.Lit(new Color(0.24f, 0.135f, 0.08f), 0.12f);
        var pillarMat = ProtoArt.Lit(new Color(0.15f, 0.155f, 0.165f), 0.2f, 0.5f);

        ProtoArt.Prim(PrimitiveType.Cube, "Floor", arena.transform, new Vector3(0f, -0.5f, 0f),
                      new Vector3(h * 2f, 1f, h * 2f), floorMat, true, false);

        float t = 1f;
        ProtoArt.Prim(PrimitiveType.Cube, "Wall_N", arena.transform, new Vector3(0f, wallHeight * 0.5f, h + t * 0.5f),
                      new Vector3(h * 2f + t * 2f, wallHeight, t), wallMat);
        ProtoArt.Prim(PrimitiveType.Cube, "Wall_S", arena.transform, new Vector3(0f, wallHeight * 0.5f, -h - t * 0.5f),
                      new Vector3(h * 2f + t * 2f, wallHeight, t), wallMat);
        ProtoArt.Prim(PrimitiveType.Cube, "Wall_E", arena.transform, new Vector3(h + t * 0.5f, wallHeight * 0.5f, 0f),
                      new Vector3(t, wallHeight, h * 2f), wallMat);
        ProtoArt.Prim(PrimitiveType.Cube, "Wall_W", arena.transform, new Vector3(-h - t * 0.5f, wallHeight * 0.5f, 0f),
                      new Vector3(t, wallHeight, h * 2f), wallMat);

        // Hand-placed cover. Positions are authored so they break sightlines between the
        // egg clusters without ever sealing one off completely.
        AddCrate(arena.transform, -8f, -6f, 3.0f, 2.5f, 3.0f, 0f, crateMat);
        AddCrate(arena.transform, 6f, -9f, 2.5f, 3.5f, 2.5f, 22f, rustMat);
        AddPillar(arena.transform, 13f, -2f, 1.6f, 5f, pillarMat);
        AddCrate(arena.transform, -14f, 3f, 4.0f, 2.0f, 3.0f, -12f, crateMat);
        AddPillar(arena.transform, -3f, 8f, 1.6f, 5f, pillarMat);
        AddCrate(arena.transform, 8f, 6f, 3.0f, 3.0f, 2.0f, 40f, crateMat);
        AddCrate(arena.transform, 0f, -2f, 6.0f, 1.6f, 1.0f, 0f, rustMat);
        AddCrate(arena.transform, -9f, 14f, 3.0f, 2.5f, 3.0f, 15f, crateMat);
        AddCrate(arena.transform, 16f, 12f, 2.5f, 3.0f, 2.5f, -30f, crateMat);
        AddPillar(arena.transform, -16f, -12f, 1.8f, 5.5f, pillarMat);
        AddCrate(arena.transform, 3f, 15f, 5.0f, 1.8f, 1.0f, 8f, rustMat);
        AddCrate(arena.transform, -6f, -14f, 2.0f, 2.5f, 2.0f, -18f, crateMat);
    }

    void AddCrate(Transform parent, float x, float z, float sx, float sy, float sz, float yaw, Material mat)
    {
        var go = ProtoArt.Prim(PrimitiveType.Cube, "Crate", parent, new Vector3(x, sy * 0.5f, z),
                               new Vector3(sx, sy, sz), mat);
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    void AddPillar(Transform parent, float x, float z, float d, float height, Material mat)
    {
        ProtoArt.Prim(PrimitiveType.Cylinder, "Pillar", parent, new Vector3(x, height * 0.5f, z),
                      new Vector3(d, height * 0.5f, d), mat);
    }

    void BuildLighting(Transform parent)
    {
        var lights = new GameObject("Lighting");
        lights.transform.SetParent(parent, false);

        var sunGo = new GameObject("KeyLight");
        sunGo.transform.SetParent(lights.transform, false);
        sunGo.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(0.55f, 0.62f, 0.78f);
        sun.intensity = 0.30f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.75f;

        // A few cold industrial lamps so the arena is navigable but never bright.
        Vector2[] lamps = { new Vector2(-11f, -11f), new Vector2(11f, -11f), new Vector2(-11f, 11f), new Vector2(2f, 4f) };
        for (int i = 0; i < lamps.Length; i++)
        {
            var lgo = new GameObject("Lamp");
            lgo.transform.SetParent(lights.transform, false);
            lgo.transform.localPosition = new Vector3(lamps[i].x, 5.2f, lamps[i].y);
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 18f;
            l.intensity = 1.15f;
            l.color = new Color(0.62f, 0.7f, 0.85f);
            l.shadows = LightShadows.None;

            ProtoArt.Prim(PrimitiveType.Cube, "LampHousing", lgo.transform, new Vector3(0f, 0.25f, 0f),
                          new Vector3(0.6f, 0.12f, 0.6f),
                          ProtoArt.Emissive(new Color(0.3f, 0.32f, 0.35f), new Color(0.4f, 0.5f, 0.65f)), false, false);
        }
    }

    // ------------------------------------------------------------- player rig

    /// <summary>Offline entry point: make the GameObject, then build the rig onto it.</summary>
    Transform BuildPlayer(Transform parent, out FlamethrowerController flamer,
                          out PlayerHealth health, out DebugTools debug)
    {
        var playerGo = new GameObject("Player");
        playerGo.transform.SetParent(parent, false);
        playerGo.transform.position = PlayerSpawnPosition(0);
        playerGo.transform.rotation = Quaternion.identity;
        return BuildLocalPlayerRig(playerGo, out flamer, out health, out debug);
    }

    /// <summary>Spawn position for player index i, fanned out so co-op players do not overlap.</summary>
    public Vector3 PlayerSpawnPosition(int index)
    {
        const float spread = 2.5f;
        return new Vector3(playerSpawnXZ.x + index * spread, 1.1f, playerSpawnXZ.y);
    }

    /// <summary>
    /// Builds the full first-person rig - camera, weapon, input, HUD hooks - onto an existing
    /// GameObject. Public so the Net layer can attach it to the locally owned network player.
    /// </summary>
    public Transform BuildLocalPlayerRig(GameObject playerGo, out FlamethrowerController flamer,
                                         out PlayerHealth health, out DebugTools debug)
    {
        var cc = playerGo.AddComponent<CharacterController>();
        cc.radius = 0.4f;
        cc.height = 1.8f;
        cc.center = new Vector3(0f, 0.9f, 0f);
        cc.slopeLimit = 55f;
        cc.stepOffset = 0.4f;

        var pivotGo = new GameObject("LookPivot");
        pivotGo.transform.SetParent(playerGo.transform, false);
        pivotGo.transform.localPosition = new Vector3(0f, 1.62f, 0f);

        var camGo = new GameObject("PlayerCamera");
        camGo.transform.SetParent(pivotGo.transform, false);
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.04f;
        cam.farClipPlane = 220f;
        cam.fieldOfView = 75f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.028f, 0.032f, 0.04f);

        // Each machine listens from its locally owned first-person camera. Remote avatars never
        // build a camera, but a prototype can be launched from an arbitrary scene that still has
        // Unity's default Main Camera and AudioListener, so silence any pre-existing listeners.
        foreach (var listener in FindObjectsByType<AudioListener>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
            listener.enabled = false;

        camGo.AddComponent<AudioListener>();

        var shake = camGo.AddComponent<SimpleCameraShake>();

        var fps = playerGo.AddComponent<FirstPersonController>();
        fps.cam = cam;
        fps.lookPivot = pivotGo.transform;
        fps.walkSpeed = playerWalkSpeed;
        fps.sprintSpeed = playerSprintSpeed;
        fps.mouseSensitivity = mouseSensitivity;
        fps.jumpHeight = jumpHeight;

        health = playerGo.AddComponent<PlayerHealth>();
        health.maxHealth = playerHealth;
        health.shake = shake;

        // ---- weapon model + nozzle ----
        var weaponRoot = new GameObject("WeaponRoot");
        weaponRoot.transform.SetParent(camGo.transform, false);
        weaponRoot.transform.localPosition = new Vector3(0.3f, -0.28f, 0.42f);
        weaponRoot.transform.localRotation = Quaternion.Euler(0f, -4f, 0f);
        BuildWeaponModel(weaponRoot.transform);

        var nozzleGo = new GameObject("Nozzle");
        nozzleGo.transform.SetParent(camGo.transform, false);
        nozzleGo.transform.localPosition = new Vector3(0.22f, -0.14f, 0.55f);
        nozzleGo.transform.localRotation = Quaternion.identity;

        flamer = playerGo.AddComponent<FlamethrowerController>();
        flamer.nozzle = nozzleGo.transform;
        flamer.weaponRoot = weaponRoot.transform;
        flamer.playerRoot = playerGo.transform;
        flamer.shake = shake;
        flamer.flameRange = flameRange;
        flamer.coneAngle = flameConeAngle;
        flamer.flameDamagePerSecond = flameDamagePerSecond;
        flamer.edgeDamageMultiplier = flameEdgeMultiplier;
        flamer.maxRangeDamageMultiplier = flameRangeMultiplier;
        flamer.fuelCapacity = fuelCapacity;
        flamer.fuelPerSecond = fuelPerSecond;
        flamer.refillDuration = refillDuration;
        flamer.fireRumble = fireRumble;
        flamer.igniteKick = igniteKick;
        flamer.weaponRecoil = weaponRecoil;
        flamer.drawDebugGizmos = drawGizmos;

        var grenades = playerGo.AddComponent<GrenadeThrower>();
        grenades.throwOrigin = nozzleGo.transform;
        grenades.flamethrower = flamer;
        grenades.shake = shake;
        grenades.ownerCollider = cc;
        grenades.fuelCostPerThrow = grenadeFuelCost;
        grenades.throwCooldown = grenadeCooldown;
        grenades.throwSpeed = grenadeThrowSpeed;
        grenades.throwArc = grenadeThrowArc;
        grenades.fuseTime = grenadeFuseTime;
        grenades.blastRadius = grenadeBlastRadius;
        grenades.blastDamage = grenadeBlastDamage;
        grenades.edgeDamageFraction = grenadeEdgeDamageFraction;
        grenades.damagesPlayers = grenadesDamagePlayers;
        grenades.playerDamageMultiplier = grenadePlayerDamageMultiplier;

        debug = playerGo.AddComponent<DebugTools>();
        debug.enableDebugKeys = enableDebugKeys;
        debug.player = playerGo.transform;
        debug.flamethrower = flamer;

        NetState.RegisterPlayer(playerGo.transform);
        return playerGo.transform;
    }

    /// <summary>
    /// A body for a player driven by someone else's machine: visible, damageable, collidable,
    /// but no camera, no audio listener, no input, no HUD. Used by the Net layer for non-owners.
    /// </summary>
    public PlayerHealth BuildRemoteAvatar(GameObject go)
    {
        var cc = go.AddComponent<CharacterController>();
        cc.radius = 0.4f;
        cc.height = 1.8f;
        cc.center = new Vector3(0f, 0.9f, 0f);
        cc.enabled = false;   // driven by NetworkTransform, not by physics

        var suit = ProtoArt.Lit(new Color(0.2f, 0.32f, 0.42f), 0.3f, 0.2f);
        var visor = ProtoArt.Emissive(new Color(0.1f, 0.2f, 0.25f), new Color(0.2f, 0.9f, 1.1f), 0.6f);
        var metal = ProtoArt.Lit(new Color(0.17f, 0.175f, 0.185f), 0.45f, 0.7f);

        ProtoArt.Prim(PrimitiveType.Capsule, "Torso", go.transform, new Vector3(0f, 0.95f, 0f),
                      new Vector3(0.62f, 0.55f, 0.62f), suit, false);
        ProtoArt.Prim(PrimitiveType.Sphere, "Head", go.transform, new Vector3(0f, 1.62f, 0f),
                      new Vector3(0.36f, 0.36f, 0.36f), suit, false);
        ProtoArt.Prim(PrimitiveType.Cube, "Visor", go.transform, new Vector3(0f, 1.63f, 0.16f),
                      new Vector3(0.26f, 0.11f, 0.09f), visor, false, false);
        ProtoArt.Prim(PrimitiveType.Cube, "Tank", go.transform, new Vector3(0f, 1.0f, -0.28f),
                      new Vector3(0.34f, 0.5f, 0.2f), metal, false);
        ProtoArt.Prim(PrimitiveType.Cube, "Weapon", go.transform, new Vector3(0.3f, 1.1f, 0.34f),
                      new Vector3(0.12f, 0.12f, 0.6f), metal, false);

        // A friendly marker light so you can find each other in a dark room.
        var lgo = new GameObject("BuddyLight");
        lgo.transform.SetParent(go.transform, false);
        lgo.transform.localPosition = new Vector3(0f, 1.9f, 0f);
        var l = lgo.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 5f;
        l.intensity = 0.9f;
        l.color = new Color(0.3f, 0.85f, 1f);
        l.shadows = LightShadows.None;

        var health = go.AddComponent<PlayerHealth>();
        health.maxHealth = playerHealth;
        health.isLocalPlayer = false;
        health.netRemote = true;

        NetState.RegisterPlayer(go.transform);
        return health;
    }

    void BuildWeaponModel(Transform wr)
    {
        var metal = ProtoArt.Lit(new Color(0.17f, 0.175f, 0.185f), 0.45f, 0.7f);
        var dark = ProtoArt.Lit(new Color(0.09f, 0.09f, 0.1f), 0.3f, 0.4f);
        var hot = ProtoArt.Emissive(new Color(0.25f, 0.13f, 0.06f), new Color(1.6f, 0.55f, 0.12f), 0.5f);

        ProtoArt.Prim(PrimitiveType.Cube, "Tank", wr, new Vector3(-0.03f, 0.07f, -0.30f),
                      new Vector3(0.17f, 0.27f, 0.17f), metal, false, false);
        ProtoArt.Prim(PrimitiveType.Cube, "Tank2", wr, new Vector3(0.06f, 0.02f, -0.26f),
                      new Vector3(0.10f, 0.20f, 0.10f), dark, false, false);
        ProtoArt.Prim(PrimitiveType.Cube, "Body", wr, new Vector3(0f, 0.02f, 0.06f),
                      new Vector3(0.09f, 0.10f, 0.44f), metal, false, false);
        ProtoArt.Prim(PrimitiveType.Cube, "Grip", wr, new Vector3(0f, -0.09f, -0.04f),
                      new Vector3(0.06f, 0.15f, 0.07f), dark, false, false);

        var barrel = ProtoArt.Prim(PrimitiveType.Cylinder, "Barrel", wr, new Vector3(0f, 0.02f, 0.34f),
                                   new Vector3(0.055f, 0.13f, 0.055f), dark, false, false);
        barrel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

        var ring = ProtoArt.Prim(PrimitiveType.Cylinder, "MuzzleRing", wr, new Vector3(0f, 0.02f, 0.47f),
                                 new Vector3(0.10f, 0.02f, 0.10f), hot, false, false);
        ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

        // Pilot light: tiny always-on flame so the weapon reads as "armed".
        ProtoArt.Prim(PrimitiveType.Sphere, "PilotFlame", wr, new Vector3(0.05f, 0.06f, 0.46f),
                      new Vector3(0.035f, 0.035f, 0.035f), hot, false, false);
        var plGo = new GameObject("PilotLight");
        plGo.transform.SetParent(wr, false);
        plGo.transform.localPosition = new Vector3(0.05f, 0.06f, 0.46f);
        var pl = plGo.AddComponent<Light>();
        pl.type = LightType.Point;
        pl.range = 1.6f;
        pl.intensity = 1.1f;
        pl.color = new Color(1f, 0.6f, 0.2f);
        pl.shadows = LightShadows.None;
    }

    // ------------------------------------------------------------- systems

    FuelStation BuildFuelStation(Transform parent)
    {
        var go = new GameObject("FuelStation");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(fuelStationXZ.x, 0f, fuelStationXZ.y);
        var st = go.AddComponent<FuelStation>();
        st.radius = fuelStationRadius;
        return st;
    }

    EggSpawner BuildSpawner(Transform parent, Transform player)
    {
        var go = new GameObject("EggSpawner");
        go.transform.SetParent(parent, false);

        var eggParent = new GameObject("Eggs");
        eggParent.transform.SetParent(parent, false);

        var sp = go.AddComponent<EggSpawner>();
        sp.player = player;
        sp.eggParent = eggParent.transform;
        sp.initialEggCount = initialEggCount;
        sp.maxActiveEggs = maxActiveEggs;
        sp.spawnInterval = eggSpawnInterval;
        sp.finalSpawnInterval = eggSpawnIntervalFinal;
        sp.incubationMin = incubationMin;
        sp.incubationMax = incubationMax;
        sp.incubationEndScale = incubationEndScale;
        sp.eggHealth = eggHealth;
        sp.eggIgniteSeconds = eggIgniteSeconds;
        sp.eggBurnDuration = eggBurnDuration;
        sp.eggBurnDamagePerSecond = eggBurnDamagePerSecond;
        sp.burningPausesIncubation = burningPausesIncubation;
        sp.minSpawnDistanceFromPlayer = minSpawnDistanceFromPlayer;
        sp.drawSpawnGizmos = drawGizmos;
        sp.initialClusterSeed = initialClusterSeed;
        sp.clusterSize = 3;
        sp.spawnPoints = BuildSpawnPoints(go.transform, out List<Transform> clusters);
        sp.clusterPoints = clusters;

        return sp;
    }

    /// <summary>
    /// Four tight clusters plus scattered singles. The clusters exist specifically so the
    /// player can find angles that cook three eggs in one sweep - that is the fun test.
    /// </summary>
    List<Transform> BuildSpawnPoints(Transform parent, out List<Transform> clusters)
    {
        var list = new List<Transform>();
        clusters = new List<Transform>();

        Vector2[] clusterCentres =
        {
            new Vector2(-11f, -3f),
            new Vector2(5f, 2f),
            new Vector2(-4f, 12f),
            new Vector2(12f, -7f)
        };
        Vector2[] clusterOffsets =
        {
            new Vector2(-0.9f, -0.5f),
            new Vector2(0.8f, 0.4f),
            new Vector2(-0.3f, 0.95f)
        };

        for (int c = 0; c < clusterCentres.Length; c++)
        {
            for (int i = 0; i < clusterOffsets.Length; i++)
            {
                var p = MakePoint(parent, clusterCentres[c] + clusterOffsets[i], "ClusterPoint");
                list.Add(p);
                clusters.Add(p);
            }
        }

        Vector2[] singles =
        {
            new Vector2(-16f, 6f), new Vector2(0f, 5f), new Vector2(9f, 13f),
            new Vector2(-13f, -12f), new Vector2(2f, -8f), new Vector2(16f, 2f),
            new Vector2(-7f, 17f), new Vector2(14f, 17f), new Vector2(-17f, 15f)
        };
        for (int i = 0; i < singles.Length; i++)
            list.Add(MakePoint(parent, singles[i], "SpawnPoint"));

        return list;
    }

    Transform MakePoint(Transform parent, Vector2 xz, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(xz.x, 0f, xz.y);

        // Faint scorch decal so spawn locations read in-world as "infested ground".
        ProtoArt.Prim(PrimitiveType.Cylinder, "Patch", go.transform, new Vector3(0f, 0.012f, 0f),
                      new Vector3(1.5f, 0.012f, 1.5f),
                      ProtoArt.Lit(new Color(0.14f, 0.16f, 0.11f), 0.05f), false, false);
        return go.transform;
    }

    /// <summary>
    /// Installed by the Net layer. When set, creatures are created as networked objects.
    /// Offline this stays null.
    /// </summary>
    [HideInInspector] public System.Func<Vector3, CreatureController> networkCreatureFactory;

    public CreatureController SpawnCreature(Vector3 position)
        => SpawnCreatureVariant(position, CreatureController.CreatureKind.Drone);

    public CreatureController SpawnCreatureVariant(Vector3 position, CreatureController.CreatureKind kind)
    {
        if (root == null) return null;

        CreatureController c;

        if (networkCreatureFactory != null)
        {
            c = networkCreatureFactory(position + Vector3.up * 0.1f);
            if (c == null) return null;
        }
        else
        {
            var go = new GameObject("Creature");
            go.transform.SetParent(root.transform, true);
            go.transform.position = position + Vector3.up * 0.1f;
            c = go.AddComponent<CreatureController>();
        }

        float hp = creatureHealth;
        float speed = creatureSpeed;
        float damage = creatureDamage;
        float ignite = creatureIgniteSeconds;

        if (kind == CreatureController.CreatureKind.Skitterer)
        {
            hp *= 0.55f;
            speed *= 1.75f;
            damage *= 0.65f;
            ignite *= 0.55f;
        }
        else if (kind == CreatureController.CreatureKind.Tank)
        {
            hp *= 2.5f;
            speed *= 0.58f;
            damage *= 1.55f;
            ignite *= 1.55f;
        }

        c.Configure(hp, speed, damage, creatureAttackInterval,
                    ignite, creatureBurnDuration, creatureBurnDamagePerSecond);
        c.ConfigureVariant(kind);
        c.attackRange = creatureAttackRange;
        c.burningSpeedMultiplier = creatureBurningSpeedMultiplier;

        // Target is acquired on the creature's first tick via NetState.NearestPlayer, so co-op
        // works with no extra wiring.
        return c;
    }
}
