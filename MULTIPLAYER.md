# Co-op setup — Burn Before They Hatch

Two-player co-op over Netcode for GameObjects, host-authoritative, connecting by direct IP.

**Read section 4 before you start debugging.** This layer was written without a compiler or two
running instances to test against, so treat it as a scaffold that needs a shakedown pass rather
than a finished feature.

---

## 1. One-time setup

**1. Let the package install.** `com.unity.netcode.gameobjects` version `2.0.0` is in
`Packages/manifest.json`. Open the project and let Unity resolve it. If you get a package
resolution error, delete that line and install it from **Window → Package Manager → Unity Registry
→ Netcode for GameObjects → Install** — that guarantees a version valid for your editor.

> **NGO needs two built-in modules this project didn't originally include.** `Physics 2D` (its
> `NetworkRigidBodyBase` references `Rigidbody2D`) and `Animation` (its `NetworkAnimator`
> references `Animator`). Both are now in the manifest as `com.unity.modules.physics2d` and
> `com.unity.modules.animation`. If you ever see `error CS1069: The type name 'X' could not be
> found in the namespace 'UnityEngine'`, that's a stripped built-in module — the error message
> names the package to re-enable, and you add it as `com.unity.modules.<name>` in the manifest.
> Nothing in the game itself uses 2D physics or animation; they're purely NGO's compile-time
> dependencies.

**2. Bake the network prefabs.** In the menu bar: **Burninator → Bake Network Prefabs**.

This creates five prefabs in `Assets/Resources/BurninatorNet/`. You must do this before the first
run and again if you ever move or rename the networked scripts. **Burninator → Check Multiplayer
Setup** verifies they exist.

Why this step exists: the prototype builds everything procedurally at runtime, but NGO identifies
objects across machines by a hash derived from a prefab *asset* on disk. The baker bridges the two
by creating tiny prefabs carrying only the network components — all the visuals are still grown at
runtime in `Awake` on both machines.

**3. Press Play.** You now get a menu with **Host**, **Join**, and **Single player**.

---

## 2. Connecting to your buddy

> ### Your public IP will not work
>
> The address from *whatismyipaddress.com* (e.g. `73.11.193.128`) is your **router**, not your PC.
> When your buddy sends a packet there, your router receives it, finds no NAT table entry saying
> which machine on your LAN asked for it, and drops it. Unity never sees a thing, so the client
> just sits on "Connecting..." until it times out with nothing useful to report.
>
> This is the single most common way this fails. The game now shows you which of your addresses
> are actually dialable — on the menu, expand **"Which address do I send him?"**. A green
> `SEND THIS ONE` entry is what you want.

Direct IP, so you need to be reachable. The path I'd recommend, in order:

All three of these are **free** for two people. Pick one, install it on both machines, and the game
will show you the address to send.

**Radmin VPN — free, no account limits, made for exactly this.** Windows only, no signup tier to
worry about, no device cap. One of you creates a network with a name and password, the other joins
it. Hands out `26.x.x.x` addresses. If you just want this working tonight with zero fuss, use this.

**Tailscale — free on the Personal plan.** The paid tiers are for businesses; Personal covers up to
6 users with unlimited personal devices and doesn't expire. Hands out `100.x.y.z` addresses.

> #### Installing it on both machines is NOT enough
>
> Tailscale networks are per-account. Two separate installs are two separate private networks that
> cannot see each other. You have to explicitly link them, and there are two ways:
>
> **A — Invite him to your tailnet** (best if you'll take turns hosting)
> 1. Go to [login.tailscale.com/admin/users](https://login.tailscale.com/admin/users)
> 2. **Invite external users** → enter his email, or generate a link
> 3. Send him the link; he clicks it and accepts
> 4. Done — you're on one network, either of you can host
>
> Invites expire after 30 days if unused. The free Personal plan allows up to 6 users, so this
> costs nothing.
>
> **B — Share just your PC** (more locked down)
> 1. Go to [login.tailscale.com/admin/machines](https://login.tailscale.com/admin/machines)
> 2. Find your gaming PC → **⋯** menu → **Share**
> 3. Send him the share link; he accepts, and your machine shows up in his device list
>
> He gets access to that one machine and nothing else on your network. **But sharing is
> one-directional** — he can reach your PC, you cannot reach his. Fine while you're always the
> host; if he wants to host, he has to share his machine back to you.
>
> You can tell which method is in play from the hostname: a shared device shows up as something
> like `device-of-shared-to-user`, whereas a device on your own tailnet keeps its real machine name.
> If you plan to swap who hosts, use method A instead — otherwise you will get a working connection
> in one direction and an inexplicable timeout in the other.
>
> **Either way, both of you need Tailscale actually running and showing Connected.** Verify with
> `tailscale ping <his-machine-name>` from a terminal, or just check that his machine appears in
> your Tailscale device list with a green dot.

**ZeroTier — free tier, cross-platform.** Use this instead of Radmin if either of you is on Mac or
Linux. One of you creates a network, the other joins by network ID, and you approve them in the web
console.

Whichever you pick, click **Host**, then read the green `SEND THIS ONE` address off the menu (or off
the top of the screen while waiting) and send that. The game recognises Tailscale, ZeroTier, Radmin,
Hamachi, NetBird, SoftEther and WireGuard adapters, and also recognises their address ranges in case
the adapter has been renamed.

**Windows Firewall.** The first time you host, Windows will ask whether to allow the app on the
network. Tick **both** Private and Public — Tailscale's adapter is often classified as Public, and
allowing only Private silently blocks your buddy. If you dismissed that prompt already, fix it in
*Windows Security → Firewall & network protection → Allow an app through firewall*.

**Same LAN.** If you're in the same building, just use the host's local IP (`ipconfig` on Windows,
usually `192.168.x.x`). Nothing else needed.

**Port forwarding.** Forward UDP `7777` to the host machine and give out your public IP. Works, but
needs router access and breaks when your ISP rotates your address.

Both machines must use the same port. The default is `7777`.

---

## 3. How it's wired

**The arena is not networked.** Floor, walls, crates, lighting, fuel station and spawn points are
identical deterministic geometry, so both machines build their own copy locally. Only things that
move or change state cross the wire. This keeps bandwidth tiny and sidesteps scene synchronisation
entirely (`EnableSceneManagement = false`).

**Authority split:**

| Thing | Who decides | How it replicates |
|---|---|---|
| Your movement and aim | You (owner) | `ClientNetworkTransform` |
| Your health | Host | `NetworkVariable`, mirrored back to you |
| Your fuel | You, locally | Not replicated — it's your HUD only |
| Flame damage | Host | Client sends (firing, origin, direction); host runs the same cone test |
| Eggs | Host | Burn state at 15 Hz; the incubation clock runs locally on both from one duration |
| Creatures | Host | Server-authoritative `NetworkTransform` + burn state |
| Grenades | Host | Host owns the physics; blast VFX fire everywhere by RPC |
| Match state | Host | One snapshot struct at 10 Hz |

**Co-op rule changes.** One death no longer ends the run — the match is lost only when *both*
players are down. Creatures re-target the nearest living player every 0.4 s and give up on downed
ones. Eggs won't spawn within 7 m of *either* player. Grenades hurt players by default, including
your buddy, which is either the best or worst part of this build depending on your friendship.

**Restart** is host-only (`R`). Online it does a soft reset — despawn everything networked, zero
the counters, respawn both players — rather than rebuilding the arena, which would fight NGO's
object lifetimes.

**The deletable-multiplayer rule.** Nothing outside `Assets/Scripts/Net/` references
`Unity.Netcode`. Gameplay talks to the network only through `NetState.IsServer`, which returns
`true` when nothing is running. Delete the `Net` folder and the `Resources/BurninatorNet` folder
and you're back to the working single-player prototype with no other edits. I verified this
one-way dependency mechanically.

---

## 4. When it misbehaves — check these first

**Press `F9` for the connection log.** It appears automatically while connecting and after any
failure, and there's a **Copy log** button that puts the whole thing on your clipboard. This works
in a build, where there is no Unity console — which matters, because the person who cannot connect
is usually the one running the build.

The log tells you which stage you reached:

| Last line you see | What it means |
|---|---|
| `Prefabs player=False ...` | You never baked. Run **Burninator → Bake Network Prefabs**. |
| `StartClient returned true` then silence | Packets are leaving but nothing answers. Address, firewall or NAT — not a code problem. |
| `OnClientConnected` then silence | Transport is fine; something in the netcode is failing. Prefab hash mismatch is the prime suspect (see 4b). |
| `NetPlayer spawned ... Built LOCAL player rig` | You're in. Anything broken past this point is gameplay, not connection. |
| `First egg received from the host` | Host→client replication is confirmed working. |

Connection now gives up after 15 seconds (`Connect Timeout Seconds` on `NetworkBootstrap`) instead
of sitting there indefinitely. NGO's own verbose logging is on by default via
`Verbose Netcode Logging`; turn it off once things work, it's noisy.

Ordered by how likely I think each one is.

**0. Mouse disappears on the join screen.** *Fixed.* `ArenaBootstrap.Build()` used to lock the
cursor unconditionally, including on a client where the arena is built *before* connecting — so the
Connecting screen appeared with no usable mouse and Cancel could not be clicked. It looked exactly
like a hang. The cursor is now only grabbed when a controllable rig actually exists.

**0b. ICMP works but the game times out → the HOST's firewall.** Confirmed case: `tailscale ping`
returned `pong ... in 59ms`, so the machine was reachable, but the join still timed out. That
combination means the network is fine and UDP on the game port is being dropped.

Windows only prompts once to allow an app through the firewall, and it defaults to **Private
networks only** — but a mesh-VPN adapter is usually classified **Public**, so allowing only Private
silently blocks exactly this traffic.

On the **host** machine, run PowerShell as Administrator:

```powershell
New-NetFirewallRule -DisplayName "Burninator UDP 7777" -Direction Inbound `
  -Protocol UDP -LocalPort 7777 -Action Allow -Profile Any
```

`-Profile Any` is the important part — it covers Public as well as Private. To undo it later:
`Remove-NetFirewallRule -DisplayName "Burninator UDP 7777"`.

Or via the GUI: *Windows Security → Firewall & network protection → Allow an app through firewall*,
find **Unity Editor** (if hosting from the editor) or your built exe, and tick **both** Private and
Public.

Also have the host press **F9** and confirm the log says `OnServerStarted - host is listening.`
If that line is missing, they never actually started hosting.

**1. "Network prefabs are missing."** You skipped the bake step, or moved a script and invalidated
the prefabs. Re-run **Burninator → Bake Network Prefabs** — but read 4b first if you are sharing
via git.

**2. Client connects but sees an empty arena.** The most likely real bug. Egg and creature spawns
are host-only, so if the client believes it's the server it either spawns duplicates or nothing
lands. Check `NetState.IsServer` on the client — the `intendOnline`/`intendServer` flags in
`NetworkBootstrap` exist specifically to cover the window between building the arena and
`StartClient()` returning, and that ordering is the fiddliest part of this layer.

**3. `GlobalObjectIdHash` / "prefab not registered" errors.** Both machines must load the *same*
prefab assets. If you baked on one machine and sent a build to your buddy, rebuild after baking.
The registration order in `LoadPrefabs()` must also match — it's deterministic, but worth checking
if hashes disagree.

**4. Two AudioListeners.** If the remote player somehow gets a full rig instead of the avatar,
`NetPlayer.BuildRemoteBody` isn't being taken. Check `IsOwner` at spawn time.

**5. Creature jitter.** Their `CharacterController` is disabled on clients so `NetworkTransform`
can drive them. If one slips through enabled, they'll fight and vibrate.

**6. Grenades detonating twice.** Damage is host-only (`NetState.IsServer` gate in `Grenade.Update`).
If a client applies damage too, that gate isn't holding.

**7. `NetworkConfig` null reference on startup.** I create `NetworkManager` at runtime and
defensively construct `NetworkConfig` if it's null. If NGO 2.x doesn't like being added via
`AddComponent`, the fix is to put a NetworkManager GameObject in the scene instead and have
`NetworkBootstrap` find it rather than build it.

**8. NGO 2.x API drift.** I wrote against `AddNetworkPrefab`, `NetworkVariable<T>` with explicit
read/write permissions, `[ServerRpc]`/`[ClientRpc]`, and `OnIsServerAuthoritative()`. All are
stable 2.x API, but if your installed version differs the compile errors will point straight at them.

---

## 4b. Sharing the project over git — READ THIS

If your buddy has Unity and pulls the repo rather than running a build, there is one rule:

> ### Only ONE of you ever runs "Bake Network Prefabs". Commit the result.
>
> NGO identifies objects across machines by `GlobalObjectIdHash`, which is derived from the
> prefab's **asset GUID** — the one stored in the `.meta` file. Baking regenerates those files with
> **new GUIDs**. So if you both bake independently, your `NetEgg.prefab.meta` and his will disagree,
> the hashes will not match, and spawns will be rejected. You will connect fine and then see
> nothing replicate, which is a genuinely confusing failure to debug.
>
> Bake once, commit `Assets/Resources/BurninatorNet/` **including the `.meta` files**, and have him
> pull. He should never touch the bake menu unless you both re-pull afterwards.

The current GUIDs, so you can confirm you're in sync (`grep guid Assets/Resources/BurninatorNet/*.meta`):

```
NetCreature  e97f37c6b996b1640a110f71c68d0545
NetEgg       bce9d18dee3fcf644aaeae0a72029934
NetGame      6f9a0435bebc6f843bcfb15bf4c8beee
NetGrenade   2c0e40dfe8e865645bd317390e3fcee1
NetPlayer    83f71d86a5fcf83479a4c0cb69ef786f
```

If those five strings differ between your machines, that is your bug. Re-sync before debugging
anything else.

`.gitignore` already excludes `Library/`, `Temp/`, `Builds/` and the IDE files, so the repo stays
small. Everything under `Assets/` and `ProjectSettings/` is tracked and should be.

---

## 5. Sending your buddy a build

**File → Build Settings → Windows → Build.** Make sure `Assets/Scenes/Burninator.unity` is the only
scene in the list (it should already be there).

Zip the whole output folder — the `.exe` alone won't run, it needs the `_Data` folder beside it.

Bake the prefabs **before** building; they need to be in the build's `Resources`.

One build works for both of you: whoever clicks Host is the host.

---

## 6. What I'd verify first, in order

1. **Single player still works.** Press Play → **Single player**. This path doesn't touch netcode
   at all, so if it's broken the problem is in my gameplay edits, not the network layer.
2. **Host alone.** Click **Host** with nobody joining. You should get a normal-looking match with
   a "HOSTING - 1 player(s)" badge. This proves prefab baking, spawning and the authority gates.
3. **Two instances on one machine.** Build once, run the `.exe`, and press Play in the editor too.
   Host in one, Join to `127.0.0.1` in the other. This is the fastest debug loop by far — do this
   before involving your friend or Tailscale, because it isolates netcode bugs from network bugs.
4. **Then** add Tailscale and a second machine.

Step 3 is the one that will save you the most time. Almost every bug in this layer will reproduce
against `127.0.0.1`.
