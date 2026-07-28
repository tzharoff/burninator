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

    [Tooltip("Address a joining client dials. Put the VPS's public IP here and every build ships " +
             "pointing at it - a player never has to be told an address. Overridden by whatever " +
             "was last typed into the menu, and by -connect on the command line.")]
    public string joinAddress = "127.0.0.1";

    [Header("Diagnostics")]
    [Tooltip("Give up and report after this many seconds of trying to connect, instead of sitting " +
             "on the Connecting screen indefinitely.")]
    public float connectTimeoutSeconds = 15f;

    [Tooltip("Turn on NGO's own verbose logging. Very noisy, very useful.")]
    public bool verboseNetcodeLogging = true;

    [Tooltip("Key that toggles the on-screen connection log.")]
    public KeyCode logToggleKey = KeyCode.F9;

    public static NetworkBootstrap Instance { get; private set; }
    public Screen State { get; private set; } = Screen.Menu;
    public string LastError { get; private set; } = "";

    // The server address outlives a session. Retyping a VPS address on every launch is the kind of
    // friction that stops you testing against the real thing.
    const string LastAddressKey = "burninator.lastServerAddress";
    const string LastPortKey    = "burninator.lastServerPort";

    NetworkManager nm;
    UnityTransport transport;
    GameObject eggPrefab, creaturePrefab, grenadePrefab, playerPrefab, gamePrefab;
    bool prefabsOk;
    bool intendOnline;
    bool intendServer;
    float connectStartedAt;

    /// <summary>Seconds spent connecting, sampled once per frame so IMGUI passes agree.</summary>
    float connectWaited;

    /// <summary>
    /// True when this process was launched with -server. A dedicated server has no local player,
    /// no menu and no output devices; it exists only to simulate the match for its clients.
    /// </summary>
    public static bool IsDedicatedServer { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void EnsureExists()
    {
        // Must exist before ArenaBootstrap.Awake so SuppressLocalPlayer can be set in time.
        if (Instance != null) return;

        // Decided before anything builds. Requiring an explicit -server means a plain -batchmode
        // run - a CI compile, or a client driven from the command line during testing - never
        // accidentally starts listening. UNITY_SERVER is set by Unity's dedicated-server build
        // target, so a purpose-built server binary needs no flag at all.
#if UNITY_SERVER
        IsDedicatedServer = true;
#else
        IsDedicatedServer = HasArg("-server");
#endif
        NetState.Headless = IsDedicatedServer;

        // Hold the arena back until a mode is chosen. Runs before ArenaBootstrap.Awake.
        ArenaBootstrap.DeferBuild = true;

        var go = new GameObject("NetworkBootstrap");
        DontDestroyOnLoad(go);
        go.AddComponent<NetworkBootstrap>();
    }

    // ---------------------------------------------------------------- command line

    static bool HasArg(string name)
    {
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
            if (string.Equals(args[i], name, System.StringComparison.OrdinalIgnoreCase)) return true;

        return false;
    }

    /// <summary>Value following a flag, or null. "-port 7776" style.</summary>
    static string ArgValue(string name)
    {
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], name, System.StringComparison.OrdinalIgnoreCase)) return args[i + 1];

        return null;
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

        // Precedence, lowest to highest: the Inspector default (the VPS), whatever was last joined
        // from the menu, then the command line. A dedicated server ignores all of it and binds
        // 0.0.0.0 - only -port applies there.
        if (!NetState.Headless)
        {
            joinAddress = PlayerPrefs.GetString(LastAddressKey, joinAddress);
            int savedPort = PlayerPrefs.GetInt(LastPortKey, port);
            if (savedPort > 0 && savedPort <= ushort.MaxValue) port = (ushort)savedPort;
        }

        string portArg = ArgValue("-port");
        if (!string.IsNullOrEmpty(portArg) && ushort.TryParse(portArg, out ushort parsed)) port = parsed;

        BuildNetworkManager();
        if (!NetState.Headless) BuildMenuCamera();
        LoadPrefabs();
    }

    /// <summary>
    /// Deliberately Start, not Awake. This component is created before the scene loads, so at Awake
    /// time ArenaBootstrap.Instance does not exist yet and EnsureArena would silently do nothing.
    /// </summary>
    void Start()
    {
        if (IsDedicatedServer) { StartDedicatedServer(); return; }

        // Test affordance, not the shipping UX: lets a client be launched straight into a session
        // from the command line so the lifecycle matrix can be driven without a human clicking.
        // The real one-button join arrives with the client UX work.
        string connect = ArgValue("-connect");
        if (!string.IsNullOrEmpty(connect))
        {
            joinAddress = connect;
            NetLog.Info("-connect " + connect + " - joining without the menu.");
            StartClient();
        }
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

    bool showLog;

    void Update()
    {
        // Camera handover, the log hotkey and the connect timeout all assume a screen and a
        // keyboard. A dedicated server has neither.
        if (NetState.Headless) return;

        // Hand over the moment the player rig's camera exists.
        if (menuCamera != null && Camera.main != null)
        {
            Destroy(menuCamera.gameObject);
            menuCamera = null;
        }

        if (Input.GetKeyDown(logToggleKey))
        {
            showLog = !showLog;

            if (State == Screen.InSession)
            {
                FirstPersonController.CursorCaptureBlocked = showLog;
                FirstPersonController.LockCursor(!showLog);
            }
        }

        // Cached once per frame. OnGUI runs several times per frame (Layout, then Repaint) and
        // MUST issue an identical set of controls each time; deriving this inside OnGUI let the
        // 5-second branch flip between the two passes, which throws "Getting control 4's position
        // in a group with only 4 controls".
        connectWaited = Time.realtimeSinceStartup - connectStartedAt;

        // Ask the NetworkManager whether we are in, rather than inferring it from the id handed to
        // OnClientConnectedCallback. NGO delivers that callback for OTHER clients too - joining a
        // running host, the first one to arrive is the host's id, not ours - so matching against
        // LocalClientId there silently misses the real "we are connected" moment. This has to come
        // before the timeout below or a live session can still be torn down on the same frame.
        if (State == Screen.Connecting && nm != null && nm.IsConnectedClient)
        {
            State = Screen.InSession;
            NetLog.Info("Connected and in session (local id " + nm.LocalClientId + ").");
        }

        // Do not sit on "Connecting" forever. Surface a diagnosis instead.
        if (State == Screen.Connecting && connectTimeoutSeconds > 0f)
        {
            float waited = connectWaited;
            if (waited >= connectTimeoutSeconds)
            {
                NetLog.Error(string.Format("Timed out after {0:0}s with no reply from {1}:{2}.",
                                           waited, joinAddress, port));
                NetLog.Error("Nothing came back at all, which means the packets are not reaching a "
                           + "listening server. In order of likelihood: the server process is not "
                           + "running, the VPS firewall or cloud security group is not allowing "
                           + "inbound UDP " + port + ", or the address is wrong.");

                if (nm != null && (nm.IsClient || nm.IsServer)) nm.Shutdown();
                intendOnline = intendServer = false;
                ArenaBootstrap.SuppressLocalPlayer = false;

                Fail("No reply from " + joinAddress + ":" + port + " after "
                   + Mathf.RoundToInt(waited) + "s.\nPress " + logToggleKey + " for the full log.");
                showLog = true;
            }
        }
    }

    void OnDestroy()
    {
        if (Instance != this) return;
        FirstPersonController.CursorCaptureBlocked = false;
        Instance = null;
        NetState.OnlineProvider = null;
        NetState.ServerProvider = null;
    }

    void BuildNetworkManager()
    {
        var go = new GameObject("NetworkManager");
        DontDestroyOnLoad(go);

        nm = go.AddComponent<NetworkManager>();

        if (nm.NetworkConfig == null)
        {
            NetLog.Warn("NetworkConfig was null after AddComponent - constructing one by hand.");
            nm.NetworkConfig = new NetworkConfig();
        }

        transport = go.AddComponent<UnityTransport>();
        nm.NetworkConfig.NetworkTransport = transport;

        if (verboseNetcodeLogging) nm.LogLevel = LogLevel.Developer;

        NetLog.Info("NetworkManager built. transport=" + transport.GetType().Name
                    + "  logLevel=" + nm.LogLevel);

        // The arena is deterministic and built locally on both machines, so there is no scene to
        // synchronise - only the spawned objects matter.
        nm.NetworkConfig.EnableSceneManagement = false;
        nm.NetworkConfig.ConnectionApproval = false;

        nm.OnClientConnectedCallback += OnClientConnected;
        nm.OnClientDisconnectCallback += OnClientDisconnected;
        nm.OnServerStarted += () => NetLog.Info("OnServerStarted - host is listening.");
        nm.OnTransportFailure += () => NetLog.Error("OnTransportFailure - the UDP transport died.");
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

        NetLog.Info(string.Format("Prefabs  player={0} egg={1} creature={2} grenade={3} game={4}",
                                  playerPrefab != null, eggPrefab != null, creaturePrefab != null,
                                  grenadePrefab != null, gamePrefab != null));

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

        NetLog.Reset();
        NetLog.Info("HOST pressed. Listening on 0.0.0.0:" + port);
        LogLocalAddresses();

        intendOnline = true;
        intendServer = true;
        ArenaBootstrap.SuppressLocalPlayer = true;
        EnsureArena();                                  // must exist before the player object spawns

        // Advertise our own overlay address but LISTEN on every interface. Using the explicit
        // three-argument overload removes any ambiguity about which NIC the socket binds to -
        // the mesh-VPN adapter has to be included or a remote join never lands.
        string advertise = NetDiagnostics.BestAddress() ?? "0.0.0.0";
        transport.SetConnectionData(advertise, port, "0.0.0.0");
        NetLog.Info("Listening on 0.0.0.0:" + port + " (advertising " + advertise + ")");

        if (nm.StartHost())
        {
            State = Screen.InSession;
            PlayerSlots.Reset();
            SpawnMatchState();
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

        NetLog.Reset();
        NetLog.Info("JOIN pressed. Target " + joinAddress + ":" + port);
        LogLocalAddresses();
        WarnAboutSuspiciousAddress(joinAddress);

        // Runs alongside the connect attempt. Tells us whether a timeout means "unreachable"
        // or "reachable but nothing is listening" - two very different problems.
        StartCoroutine(NetProbe.PingAndReport(joinAddress, port));

        intendOnline = true;
        intendServer = false;
        ArenaBootstrap.SuppressLocalPlayer = true;

        EnsureArena();
        NetLog.Info("Arena built locally (client). Eggs will arrive from the host.");

        transport.SetConnectionData(joinAddress, port);
        NetLog.Info("Transport configured. Calling StartClient...");

        connectStartedAt = Time.realtimeSinceStartup;
        State = Screen.Connecting;

        if (nm.StartClient())
        {
            NetLog.Info("StartClient returned true. Waiting for the host to answer. "
                      + "Silence from here means packets are not arriving - address, firewall or NAT.");
        }
        else
        {
            intendOnline = intendServer = false;
            ArenaBootstrap.SuppressLocalPlayer = false;
            Fail("StartClient failed. Check the address and port.");
        }
    }

    /// <summary>
    /// Headless entry point, launched as:
    ///     Spooders.x86_64 -batchmode -nographics -server [-port 7776]
    ///
    /// Unlike StartHost there is no local player, no menu and no camera - the process is purely the
    /// authority. Failures here quit with a non-zero code so a container restart policy can see them
    /// rather than leaving a live process that will never accept a connection.
    /// </summary>
    public void StartDedicatedServer()
    {
        if (!prefabsOk)
        {
            NetLog.Error("Dedicated server cannot start: " + LastError);
            Quit(1);
            return;
        }

        NetLog.Reset();
        NetLog.Info("DEDICATED SERVER starting."
                  + "  version=" + Application.version
                  + "  unity=" + Application.unityVersion
                  + "  port=" + port
                  + "  maxPlayers=" + PlayerSlots.MaxPlayers);

        intendOnline = true;
        intendServer = true;
        ArenaBootstrap.SuppressLocalPlayer = true;
        EnsureArena();

        // Bind every interface. Inside a container 0.0.0.0 is the container's own namespace, not
        // the host's - what is actually reachable is decided by the published port and the host
        // firewall, so binding loopback here would just make the server unreachable from outside.
        transport.SetConnectionData("0.0.0.0", port, "0.0.0.0");

        if (!nm.StartServer())
        {
            intendOnline = intendServer = false;
            NetLog.Error("StartServer failed. Is UDP " + port + " already in use?");
            Quit(1);
            return;
        }

        State = Screen.InSession;
        PlayerSlots.Reset();
        SpawnMatchState();

        NetLog.Info("Listening on 0.0.0.0:" + port + ". Waiting for players.");
    }

    NetworkObject matchState;

    /// <summary>
    /// Exactly one match-state replicator per session. Guarded because both entry points call it
    /// and a dedicated server outlives any number of matches.
    /// </summary>
    void SpawnMatchState()
    {
        if (matchState != null && matchState.IsSpawned) return;

        var go = Instantiate(gamePrefab);
        matchState = go.GetComponent<NetworkObject>();
        matchState.Spawn(true);
    }

    static void Quit(int code)
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit(code);
#endif
    }

    /// <summary>
    /// Give connected clients a real disconnect instead of a timeout when the process goes down.
    /// Unity runs this for SIGTERM, which is how a container stop arrives.
    /// </summary>
    void OnApplicationQuit()
    {
        if (nm == null || !(nm.IsServer || nm.IsClient)) return;

        NetLog.Info("Process is shutting down - closing the session.");
        nm.Shutdown();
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

    /// <summary>Catch addresses that are typo-shaped before spending 15 seconds finding out.</summary>
    void WarnAboutSuspiciousAddress(string address)
    {
        if (string.IsNullOrWhiteSpace(address)) { NetLog.Error("Target address is empty."); return; }

        var parts = address.Split('.');
        if (parts.Length != 4 || System.Array.Exists(parts, p => !int.TryParse(p, out _)))
        {
            NetLog.Warn("Target does not look like an IPv4 address: '" + address + "'");
            return;
        }

        int a = int.Parse(parts[0]), b = int.Parse(parts[1]), d = int.Parse(parts[3]);

        if (d == 0)
            NetLog.Warn("Target ends in .0, which is unusual for a host address. Worth "
                      + "double-checking you were not sent a network address by mistake.");

        // A plain public address is the NORMAL case now: the server lives on a VPS with a fixed
        // routable IP and no NAT in front of it. This used to warn about exactly that, back when
        // the only host was someone's home PC behind a router. Only the non-routable ranges are
        // worth a word now.
        if (a == 192 || a == 10 || (a == 172 && b >= 16 && b <= 31))
            NetLog.Warn("Target is a private LAN address. That only reaches a server on the same "
                      + "physical network - it is not the VPS.");
        else if ((a == 100 && b >= 64 && b <= 127) || a == 25 || a == 26)
            NetLog.Info("Target is a mesh-VPN address. Both machines need the VPN connected.");

        // Same-machine sanity check.
        foreach (var e in NetDiagnostics.LocalAddresses())
            if (e.address == address)
                NetLog.Warn("That is THIS machine's own address. To test locally use 127.0.0.1, "
                          + "and make sure the other instance is the one hosting.");
    }

    void LogLocalAddresses()
    {
        foreach (var e in NetDiagnostics.LocalAddresses(true))
            NetLog.Info("  local address " + e.address + "  (" + e.kind + ", " + e.adapter + ")");

        string best = NetDiagnostics.BestAddress();
        if (string.IsNullOrEmpty(best))
            NetLog.Warn("  no mesh-VPN address on this machine - if you are hosting over the "
                      + "internet, your buddy has nothing reachable to dial.");
        else
            NetLog.Info("  best address to hand out: " + best);
    }

    void OnClientConnected(ulong clientId)
    {
        NetLog.Info("OnClientConnected  id=" + clientId
                  + "  (local=" + (nm != null ? nm.LocalClientId : 0) + ")");

        // Belt and braces: this fires for other clients as well as for us, so it is not a reliable
        // arrival signal on its own. Update() polls IsConnectedClient for the authoritative answer.
        if (nm.IsClient && nm.IsConnectedClient)
        {
            State = Screen.InSession;
            NetLog.Info("Connected. Waiting for the host to spawn our player object.");
        }
    }

    void OnClientDisconnected(ulong clientId)
    {
        NetLog.Warn("OnClientDisconnected  id=" + clientId
                  + "  reason='" + (nm != null ? nm.DisconnectReason : "") + "'");

        if (!nm.IsClient || clientId != nm.LocalClientId) return;

        string reason = nm.DisconnectReason;

        if (!string.IsNullOrEmpty(reason)) { Fail("Disconnected: " + reason); return; }

        // No reason means nothing ever answered - a timeout, not a refusal. Spell out the usual
        // culprits, because "disconnected" on its own tells the player nothing actionable.
        Fail("Could not reach " + joinAddress + ":" + port + ".\n"
           + "1. Check the server is running on the VPS.\n"
           + "2. Check the VPS allows inbound UDP " + port + " - both the OS firewall and the "
           + "provider's security group, which are two separate things.\n"
           + "3. Check the address and port match what the server is bound to.\n"
           + "Press " + logToggleKey + " for the full log.");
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
    Font titleFont;

    void EnsurePixel()
    {
        if (px != null) return;
        px = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        px.SetPixel(0, 0, Color.white);
        px.Apply();
        titleFont = Resources.Load<Font>("Spooders/FingerPaint-Regular");
    }

    Vector2 logScroll;

    /// <summary>
    /// The connection log, drawn on screen. Essential because the person who cannot connect is
    /// usually running a build, where there is no Unity console to read.
    /// </summary>
    void DrawLogOverlay()
    {
        float w = Mathf.Min(880f, UnityEngine.Screen.width - 40f);
        float h = Mathf.Min(340f, UnityEngine.Screen.height * 0.45f);
        float x = UnityEngine.Screen.width * 0.5f - w * 0.5f;
        float y = UnityEngine.Screen.height - h - 20f;

        GUI.color = new Color(0.03f, 0.03f, 0.04f, 0.94f);
        GUI.DrawTexture(new Rect(x, y, w, h), px);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(x + 10f, y + 8f, w - 20f, h - 16f));

        GUILayout.BeginHorizontal();
        var title = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold };
        title.normal.textColor = new Color(0.6f, 0.85f, 1f);
        GUILayout.Label("CONNECTION LOG   (" + logToggleKey + " to hide)", title);

        if (GUILayout.Button("Copy log", GUILayout.Width(90f)))
        {
            GUIUtility.systemCopyBuffer = NetLog.Dump();
            NetLog.Info("Log copied to clipboard.");
        }
        GUILayout.EndHorizontal();

        logScroll = GUILayout.BeginScrollView(logScroll);

        var line = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
        var all = NetLog.Entries;
        for (int i = 0; i < all.Count; i++)
        {
            line.normal.textColor = NetLog.ColorFor(all[i].level);
            GUILayout.Label(string.Format("{0,6:0.00}s  {1}", all[i].time, all[i].message), line);
        }

        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    void OnGUI()
    {
        if (NetState.Headless) return;

        EnsurePixel();

        // Auto-show while connecting or after a failure; otherwise honour the toggle key.
        bool wantLog = showLog || State == Screen.Connecting || State == Screen.Failed;

        if (State == Screen.InSession)
        {
            DrawSessionBadge();
            if (showLog) DrawLogOverlay();
            return;
        }

        DrawMenu(wantLog);
        if (wantLog) DrawLogOverlay();
    }

    // Layout constants. Named because MeasureMenuHeight has to agree with what DrawMenu actually
    // draws - when the two drift the bottom button silently falls off the panel, which is exactly
    // the bug the measured height exists to prevent.
    const float MenuPadding  = 40f;   // BeginArea inset, top + bottom
    const float TitleHeight  = 62f;
    const float ToggleRow    = 26f;
    const float AddressRow   = 30f;
    const float JoinButton   = 40f;
    const float HostButton   = 34f;
    const float SingleButton = 30f;

    void DrawMenu(bool logVisible)
    {
        float sw = UnityEngine.Screen.width, sh = UnityEngine.Screen.height;
        GUI.color = new Color(0.02f, 0.02f, 0.03f, 0.9f);
        GUI.DrawTexture(new Rect(0, 0, sw, sh), px);
        GUI.color = Color.white;

        // Height has to follow the content or the JOIN button falls off the bottom once the
        // address helper is expanded.
        windowRect.height = MeasureMenuHeight();
        windowRect.x = sw * 0.5f - windowRect.width * 0.5f;

        // Sit near the top when the log is on screen, so the two panels never overlap.
        windowRect.y = logVisible ? 20f : Mathf.Max(10f, sh * 0.5f - windowRect.height * 0.5f);

        GUI.color = new Color(0.08f, 0.08f, 0.1f, 0.98f);
        GUI.DrawTexture(windowRect, px);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(windowRect.x + 24f, windowRect.y + 20f,
                                     windowRect.width - 48f, windowRect.height - MenuPadding));

        var title = new GUIStyle(GUI.skin.label)
        {
            font = titleFont,
            fontSize = 44,
            fontStyle = FontStyle.Normal,
            alignment = TextAnchor.MiddleCenter
        };
        title.normal.textColor = new Color(1f, 0.6f, 0.25f);
        GUILayout.Label("SPOODERS", title, GUILayout.Height(TitleHeight));

        if (State == Screen.Connecting) { DrawConnecting(); GUILayout.EndArea(); return; }
        if (!prefabsOk)                 { DrawPrefabsMissing(); GUILayout.EndArea(); return; }

        // Joining a server is the primary path now that the match runs on a VPS. Hosting is still
        // here because a listen server is by far the fastest way to test a change without a deploy.
        GUILayout.Space(4f);

        GUILayout.BeginHorizontal();
        GUILayout.Label("Server", GUILayout.Width(52f));
        joinAddress = GUILayout.TextField(joinAddress ?? "", GUILayout.Width(214f));
        GUILayout.Label("Port", GUILayout.Width(34f));
        string portText = GUILayout.TextField(port.ToString(), GUILayout.Width(56f));
        if (ushort.TryParse(portText, out ushort p)) port = p;
        GUILayout.EndHorizontal();

        GUILayout.Space(6f);
        if (GUILayout.Button("JOIN SERVER", GUILayout.Height(JoinButton)))
        {
            // Remember it, so joining the VPS is not a retype every launch.
            PlayerPrefs.SetString(LastAddressKey, joinAddress ?? "");
            PlayerPrefs.SetInt(LastPortKey, port);
            PlayerPrefs.Save();
            StartClient();
        }

        GUILayout.Space(10f);
        if (GUILayout.Button("HOST HERE  (others join you)", GUILayout.Height(HostButton))) StartHost();

        DrawAddressHelp();

        GUILayout.Space(10f);
        if (GUILayout.Button("Single player", GUILayout.Height(SingleButton))) StartSinglePlayer();

        if (State == Screen.Failed && !string.IsNullOrEmpty(LastError))
        {
            GUILayout.Space(8f);
            var err = new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 11 };
            err.normal.textColor = new Color(1f, 0.45f, 0.35f);
            GUILayout.Label(LastError, err);
        }

        GUILayout.EndArea();
    }

    void DrawConnecting()
    {
        // connectWaited is sampled once per frame in Update - see the note there. Do not recompute
        // it here; Layout and Repaint would disagree and IMGUI would throw.
        float waited = connectWaited;
        GUILayout.Label(string.Format("Connecting to {0}:{1} ...  ({2:0}s)", joinAddress, port, waited));

        if (waited > 5f)
        {
            var hint = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
            hint.normal.textColor = new Color(1f, 0.65f, 0.3f);
            GUILayout.Space(6f);
            GUILayout.Label("Taking a while. Check the server is actually up and that UDP " + port
                          + " is open on it. Press " + logToggleKey + " for the full log.", hint);
        }

        GUILayout.Space(8f);
        if (GUILayout.Button("Cancel", GUILayout.Height(30f))) Disconnect();
    }

    void DrawPrefabsMissing()
    {
        var warn = new GUIStyle(GUI.skin.label) { wordWrap = true };
        warn.normal.textColor = new Color(1f, 0.45f, 0.3f);
        GUILayout.Label(LastError, warn);
        GUILayout.Space(8f);
        if (GUILayout.Button("Play Single Player Anyway", GUILayout.Height(34f))) StartSinglePlayer();
    }

    bool showAddresses;

    /// <summary>Menu height, grown to fit whatever is currently visible.</summary>
    float MeasureMenuHeight()
    {
        float h = MenuPadding + TitleHeight;

        if (State == Screen.Connecting) return h + 120f;
        if (!prefabsOk)                 return h + 130f;

        h += 4f + AddressRow + 6f + JoinButton + 10f + HostButton + 10f + SingleButton;
        h += ToggleRow;                                   // the address-help toggle is always drawn

        if (showAddresses)
        {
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
            h += 8f + LastError.Split('\n').Length * 26f;

        return h;
    }

    /// <summary>
    /// Which of this machine's addresses someone else can actually dial. Only matters when hosting
    /// here - joining a VPS you type its public address in directly - so it starts collapsed.
    /// </summary>
    void DrawAddressHelp()
    {
        GUILayout.Space(6f);
        showAddresses = GUILayout.Toggle(showAddresses, "  Hosting? Which address do I send them?");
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
                ? "Waiting for players  -  no reachable address found (see the menu's address helper)"
                : "Waiting for players  -  have them join  " + best + ":" + port;

            var s2 = new GUIStyle(GUI.skin.label) { fontSize = 12 };
            s2.normal.textColor = string.IsNullOrEmpty(best)
                ? new Color(1f, 0.65f, 0.3f)
                : new Color(0.5f, 0.95f, 0.7f);
            GUI.Label(new Rect(20f, 14f, 700f, 20f), line, s2);
        }
    }
}
