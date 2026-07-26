using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

/// <summary>
/// Owns the NetworkManager, the host/join screen, and the NetState wiring.
///
/// Lives on its own GameObject created before the arena builds. It is the only thing in the
/// project that decides whether we are online, so deleting Assets/Scripts/Net reverts everything
/// to the single-player prototype.
/// </summary>
[DefaultExecutionOrder(-500)]
public class NetworkBootstrap : MonoBehaviour
{
    public enum Screen { Menu, Connecting, InSession, Failed }

    [Header("Connection")]
    [Tooltip("UDP port. Both players must use the same one.")]
    public ushort port = 7777;

    [Tooltip("Address a joining client dials. Your host's Tailscale/ZeroTier IP goes here.")]
    public string joinAddress = "127.0.0.1";

    public static NetworkBootstrap Instance { get; private set; }
    public Screen State { get; private set; } = Screen.Menu;
    public string LastError { get; private set; } = "";

    NetworkManager nm;
    UnityTransport transport;
    GameObject eggPrefab, creaturePrefab, grenadePrefab, playerPrefab, gamePrefab;
    bool prefabsOk;
    bool intendOnline;
    bool intendServer;
    float connectStartedAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void EnsureExists()
    {
        // Must exist before ArenaBootstrap.Awake so SuppressLocalPlayer can be set in time.
        if (Instance != null) return;

        // Hold the arena back until a mode is chosen. Runs before ArenaBootstrap.Awake.
        ArenaBootstrap.DeferBuild = true;

        var go = new GameObject("NetworkBootstrap");
        DontDestroyOnLoad(go);
        go.AddComponent<NetworkBootstrap>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        // The arena has to be built BEFORE StartHost/StartClient (see EnsureArena), so during that
        // window NetworkManager does not know its role yet. These "intended role" flags stop a
        // joining client from briefly believing it is the server and spawning its own eggs.
        NetState.OnlineProvider = () => intendOnline || (nm != null && (nm.IsServer || nm.IsClient));
        NetState.ServerProvider = () => (nm != null && (nm.IsServer || nm.IsClient)) ? nm.IsServer : intendServer;

        BuildNetworkManager();
        BuildMenuCamera();
        LoadPrefabs();
    }

    Camera menuCamera;

    /// <summary>
    /// The menu is shown before the arena exists, and the only other camera in the project is part
    /// of the player rig. Without this, Unity draws its "Display 1 - No cameras rendering" overlay
    /// straight across the menu.
    ///
    /// Deliberately NOT tagged MainCamera and carries no AudioListener, so it never competes with
    /// the player camera. It is destroyed as soon as a real one appears.
    /// </summary>
    void BuildMenuCamera()
    {
        var go = new GameObject("MenuCamera");
        DontDestroyOnLoad(go);

        // A vantage point over the arena, so a joining client has something to look at while it
        // waits instead of a black screen.
        go.transform.position = new Vector3(0f, 14f, -30f);
        go.transform.rotation = Quaternion.Euler(18f, 0f, 0f);

        menuCamera = go.AddComponent<Camera>();
        menuCamera.clearFlags = CameraClearFlags.SolidColor;
        menuCamera.backgroundColor = new Color(0.025f, 0.028f, 0.035f);
        menuCamera.farClipPlane = 220f;
        menuCamera.depth = -50f;
    }

    void Update()
    {
        // Hand over the moment the player rig's camera exists.
        if (menuCamera != null && Camera.main != null)
        {
            Destroy(menuCamera.gameObject);
            menuCamera = null;
        }
    }

    void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;
        NetState.OnlineProvider = null;
        NetState.ServerProvider = null;
    }

    void BuildNetworkManager()
    {
        var go = new GameObject("NetworkManager");
        DontDestroyOnLoad(go);

        nm = go.AddComponent<NetworkManager>();
        if (nm.NetworkConfig == null) nm.NetworkConfig = new NetworkConfig();

        transport = go.AddComponent<UnityTransport>();
        nm.NetworkConfig.NetworkTransport = transport;

        // The arena is deterministic and built locally on both machines, so there is no scene to
        // synchronise - only the spawned objects matter.
        nm.NetworkConfig.EnableSceneManagement = false;
        nm.NetworkConfig.ConnectionApproval = false;

        nm.OnClientConnectedCallback += OnClientConnected;
        nm.OnClientDisconnectCallback += OnClientDisconnected;
    }

    void LoadPrefabs()
    {
        playerPrefab = Resources.Load<GameObject>(NetPaths.Player);
        eggPrefab = Resources.Load<GameObject>(NetPaths.Egg);
        creaturePrefab = Resources.Load<GameObject>(NetPaths.Creature);
        grenadePrefab = Resources.Load<GameObject>(NetPaths.Grenade);
        gamePrefab = Resources.Load<GameObject>(NetPaths.Game);

        prefabsOk = playerPrefab != null && eggPrefab != null && creaturePrefab != null
                    && grenadePrefab != null && gamePrefab != null;

        if (!prefabsOk)
        {
            LastError = "Network prefabs are missing. Run  Burninator > Bake Network Prefabs  from the menu bar.";
            Debug.LogWarning("[Burninator] " + LastError);
            return;
        }

        nm.NetworkConfig.PlayerPrefab = playerPrefab;
        nm.AddNetworkPrefab(eggPrefab);
        nm.AddNetworkPrefab(creaturePrefab);
        nm.AddNetworkPrefab(grenadePrefab);
        nm.AddNetworkPrefab(gamePrefab);
    }

    // ---------------------------------------------------------------- session control

    public void StartHost()
    {
        if (!Ready()) return;

        intendOnline = true;
        intendServer = true;
        ArenaBootstrap.SuppressLocalPlayer = true;
        EnsureArena();                                  // must exist before the player object spawns
        transport.SetConnectionData("0.0.0.0", port);

        if (nm.StartHost())
        {
            State = Screen.InSession;

            // Exactly one match-state replicator for the session.
            var go = Instantiate(gamePrefab);
            go.GetComponent<NetworkObject>().Spawn(true);
        }
        else
        {
            intendOnline = intendServer = false;
            ArenaBootstrap.SuppressLocalPlayer = false;
            Fail("StartHost failed. Is the port already in use?");
        }
    }

    public void StartClient()
    {
        if (!Ready()) return;

        intendOnline = true;
        intendServer = false;
        ArenaBootstrap.SuppressLocalPlayer = true;
        EnsureArena();
        transport.SetConnectionData(joinAddress, port);

        connectStartedAt = Time.realtimeSinceStartup;

        if (nm.StartClient()) State = Screen.Connecting;
        else
        {
            intendOnline = intendServer = false;
            ArenaBootstrap.SuppressLocalPlayer = false;
            Fail("StartClient failed. Check the address and port.");
        }
    }

    /// <summary>Play alone. Nothing networked starts at all.</summary>
    public void StartSinglePlayer()
    {
        ArenaBootstrap.SuppressLocalPlayer = false;
        State = Screen.InSession;
        EnsureArena();
    }

    public void Disconnect()
    {
        if (nm != null && (nm.IsServer || nm.IsClient)) nm.Shutdown();
        intendOnline = intendServer = false;
        ArenaBootstrap.SuppressLocalPlayer = false;
        State = Screen.Menu;
        FirstPersonController.LockCursor(false);
    }

    bool Ready()
    {
        if (prefabsOk) return true;
        Fail(LastError);
        return false;
    }

    void Fail(string msg)
    {
        LastError = msg;
        State = Screen.Failed;
        Debug.LogError("[Burninator] " + msg);
    }

    /// <summary>
    /// The arena must exist before NGO spawns any player object, otherwise NetPlayer has nowhere
    /// to attach and ProtoArt.DetachedRoot is still null. Build synchronously, not via Rebuild's
    /// deferred coroutine.
    /// </summary>
    void EnsureArena()
    {
        if (ArenaBootstrap.Instance != null) ArenaBootstrap.Instance.EnsureBuilt();
    }

    void OnClientConnected(ulong clientId)
    {
        if (nm.IsClient && clientId == nm.LocalClientId) State = Screen.InSession;
    }

    void OnClientDisconnected(ulong clientId)
    {
        if (!nm.IsClient || clientId != nm.LocalClientId) return;

        string reason = nm.DisconnectReason;

        if (!string.IsNullOrEmpty(reason)) { Fail("Disconnected: " + reason); return; }

        // No reason means nothing ever answered - a timeout, not a refusal. Spell out the usual
        // culprits, because "disconnected" on its own tells the player nothing actionable.
        Fail("Could not reach " + joinAddress + ":" + port + ".\n"
           + "1. If that is a public 'what is my IP' address, it will never work - it is the "
           + "host's router, not their PC. Both of you install Tailscale and use their 100.x address.\n"
           + "2. If it is a 100.x address, check the host's Windows Firewall is allowing this app "
           + "on UDP " + port + ".\n"
           + "3. Check the host actually clicked HOST and is still sitting on that screen.");
    }

    // ---------------------------------------------------------------- spawning helpers

    public EggController SpawnEgg(Vector3 position)
    {
        if (!nm.IsServer || eggPrefab == null) return null;

        var go = Instantiate(eggPrefab, position, Quaternion.identity);
        var netObj = go.GetComponent<NetworkObject>();
        netObj.Spawn(true);
        return go.GetComponent<EggController>();
    }

    public CreatureController SpawnCreature(Vector3 position)
    {
        if (!nm.IsServer || creaturePrefab == null) return null;

        var go = Instantiate(creaturePrefab, position, Quaternion.identity);
        var netObj = go.GetComponent<NetworkObject>();
        netObj.Spawn(true);
        return go.GetComponent<CreatureController>();
    }

    public Grenade SpawnGrenade(Vector3 position, Vector3 velocity, ulong throwerClientId)
    {
        if (!nm.IsServer || grenadePrefab == null) return null;

        var go = Instantiate(grenadePrefab, position, Quaternion.identity);
        var netObj = go.GetComponent<NetworkObject>();
        netObj.Spawn(true);

        var g = go.GetComponent<Grenade>();
        var ng = go.GetComponent<NetGrenade>();
        if (ng != null) ng.ServerInitialise(velocity, throwerClientId);
        return g;
    }

    /// <summary>Despawn every networked gameplay object. Server only; used by the co-op restart.</summary>
    public void DespawnAllGameplayObjects()
    {
        if (!nm.IsServer) return;

        for (int i = EggController.Active.Count - 1; i >= 0; i--)
        {
            var e = EggController.Active[i];
            if (e == null) continue;
            var no = e.GetComponent<NetworkObject>();
            if (no != null && no.IsSpawned) no.Despawn(true);
        }

        for (int i = CreatureController.Active.Count - 1; i >= 0; i--)
        {
            var c = CreatureController.Active[i];
            if (c == null) continue;
            var no = c.GetComponent<NetworkObject>();
            if (no != null && no.IsSpawned) no.Despawn(true);
        }

        EggController.Active.Clear();
        CreatureController.Active.Clear();
    }

    // ---------------------------------------------------------------- menu UI

    Rect windowRect = new Rect(0f, 0f, 500f, 320f);
    Texture2D px;

    void OnGUI()
    {
        if (State == Screen.InSession) { DrawSessionBadge(); return; }

        if (px == null)
        {
            px = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            px.SetPixel(0, 0, Color.white);
            px.Apply();
        }

        float sw = UnityEngine.Screen.width, sh = UnityEngine.Screen.height;
        GUI.color = new Color(0.02f, 0.02f, 0.03f, 0.9f);
        GUI.DrawTexture(new Rect(0, 0, sw, sh), px);
        GUI.color = Color.white;

        // Height has to follow the content or the JOIN button falls off the bottom once the
        // address helper is expanded.
        windowRect.height = MeasureMenuHeight();
        windowRect.x = sw * 0.5f - windowRect.width * 0.5f;
        windowRect.y = Mathf.Max(10f, sh * 0.5f - windowRect.height * 0.5f);

        GUI.color = new Color(0.08f, 0.08f, 0.1f, 0.98f);
        GUI.DrawTexture(windowRect, px);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(windowRect.x + 24f, windowRect.y + 20f,
                                     windowRect.width - 48f, windowRect.height - 40f));

        var title = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold };
        title.normal.textColor = new Color(1f, 0.6f, 0.25f);
        GUILayout.Label("BURN BEFORE THEY HATCH", title);
        GUILayout.Space(6f);

        if (State == Screen.Connecting)
        {
            float waited = Time.realtimeSinceStartup - connectStartedAt;
            GUILayout.Label(string.Format("Connecting to {0}:{1} ...  ({2:0}s)", joinAddress, port, waited));

            if (waited > 5f)
            {
                var hint = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
                hint.normal.textColor = new Color(1f, 0.65f, 0.3f);
                GUILayout.Space(6f);
                GUILayout.Label("Taking a while. If that address came from 'what is my IP', it is the "
                              + "host's router rather than their PC and will never answer. Use a "
                              + "Tailscale 100.x address instead.", hint);
            }

            GUILayout.Space(8f);
            if (GUILayout.Button("Cancel", GUILayout.Height(30f))) Disconnect();
            GUILayout.EndArea();
            return;
        }

        if (!prefabsOk)
        {
            var warn = new GUIStyle(GUI.skin.label) { wordWrap = true };
            warn.normal.textColor = new Color(1f, 0.45f, 0.3f);
            GUILayout.Label(LastError, warn);
            GUILayout.Space(8f);
            if (GUILayout.Button("Play Single Player Anyway", GUILayout.Height(34f))) StartSinglePlayer();
            GUILayout.EndArea();
            return;
        }

        if (GUILayout.Button("HOST  (your buddy joins you)", GUILayout.Height(36f))) StartHost();

        DrawAddressHelp();
        GUILayout.Space(8f);

        GUILayout.BeginHorizontal();
        GUILayout.Label("Host address", GUILayout.Width(96f));
        joinAddress = GUILayout.TextField(joinAddress ?? "", GUILayout.Width(170f));
        GUILayout.Label("Port", GUILayout.Width(34f));
        string portText = GUILayout.TextField(port.ToString(), GUILayout.Width(56f));
        if (ushort.TryParse(portText, out ushort p)) port = p;
        GUILayout.EndHorizontal();

        GUILayout.Space(6f);
        if (GUILayout.Button("JOIN", GUILayout.Height(32f))) StartClient();

        GUILayout.Space(12f);
        if (GUILayout.Button("Single player", GUILayout.Height(28f))) StartSinglePlayer();

        if (State == Screen.Failed && !string.IsNullOrEmpty(LastError))
        {
            GUILayout.Space(8f);
            var err = new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 11 };
            err.normal.textColor = new Color(1f, 0.45f, 0.35f);
            GUILayout.Label(LastError, err);
        }

        GUILayout.EndArea();
    }

    bool showAddresses = true;

    /// <summary>Menu height, grown to fit whatever is currently visible.</summary>
    float MeasureMenuHeight()
    {
        if (State == Screen.Connecting) return 210f;
        if (!prefabsOk) return 230f;

        float h = 250f;                                   // title, HOST, address row, JOIN, single player

        if (showAddresses)
        {
            h += 26f;                                     // the toggle itself
            int rows = 0;
            foreach (var e in NetDiagnostics.LocalAddresses())
            {
                rows++;
                if (rows >= 6) break;
            }
            h += rows * 18f;
            if (string.IsNullOrEmpty(NetDiagnostics.BestAddress())) h += 62f;   // the warning block
        }

        if (State == Screen.Failed && !string.IsNullOrEmpty(LastError))
            h += 26f + LastError.Split('\n').Length * 26f;

        return h;
    }

    /// <summary>
    /// Spells out exactly which address to send. The number one cause of "he couldn't connect" is
    /// sending the public what-is-my-ip address, which is the router, not this PC.
    /// </summary>
    void DrawAddressHelp()
    {
        GUILayout.Space(6f);
        showAddresses = GUILayout.Toggle(showAddresses, "  Which address do I send him?");
        if (!showAddresses) return;

        var good = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold };
        good.normal.textColor = new Color(0.45f, 1f, 0.6f);

        var dim = new GUIStyle(GUI.skin.label) { fontSize = 11 };
        dim.normal.textColor = new Color(0.6f, 0.62f, 0.66f);

        var warn = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
        warn.normal.textColor = new Color(1f, 0.65f, 0.3f);

        var list = NetDiagnostics.LocalAddresses();
        int shown = 0;

        foreach (var e in list)
        {
            GUILayout.Label(e.address + "   -   " + e.Label,
                            e.kind == NetDiagnostics.Kind.Overlay ? good : dim);
            shown++;
            if (shown >= 6) break;
        }

        if (string.IsNullOrEmpty(NetDiagnostics.BestAddress()))
            GUILayout.Label("No mesh-VPN address found. Your public 'what is my IP' address will NOT "
                          + "work - that is your router, not this PC, and it drops the packet. Install "
                          + "a free mesh VPN on both machines (Tailscale Personal, ZeroTier or Radmin "
                          + "VPN all work) and use the address it gives you.", warn);
    }

    void DrawSessionBadge()
    {
        if (nm == null || !(nm.IsServer || nm.IsClient)) return;

        string role = nm.IsHost ? "HOSTING" : (nm.IsServer ? "SERVER" : "JOINED");
        int players = nm.IsServer ? nm.ConnectedClientsIds.Count : 0;
        string text = nm.IsServer ? role + "  -  " + players + " player(s)" : role;

        var s = new GUIStyle(GUI.skin.label) { fontSize = 12 };
        s.normal.textColor = new Color(0.45f, 0.85f, 1f);
        GUI.Label(new Rect(UnityEngine.Screen.width - 260f, UnityEngine.Screen.height - 26f, 250f, 20f), text, s);

        // While hosting alone, keep the joinable address on screen so it can be read off and sent
        // without leaving the game.
        if (nm.IsServer && players <= 1)
        {
            string best = NetDiagnostics.BestAddress();
            string line = string.IsNullOrEmpty(best)
                ? "Waiting for player 2  -  no Tailscale address found (see Which address do I send him?)"
                : "Waiting for player 2  -  have him join  " + best + ":" + port;

            var s2 = new GUIStyle(GUI.skin.label) { fontSize = 12 };
            s2.normal.textColor = string.IsNullOrEmpty(best)
                ? new Color(1f, 0.65f, 0.3f)
                : new Color(0.5f, 0.95f, 0.7f);
            GUI.Label(new Rect(20f, 14f, 700f, 20f), line, s2);
        }
    }
}
