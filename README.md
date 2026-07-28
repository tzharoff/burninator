# SPOODERS — prototype

A single-scene Unity 6 prototype for one question: **is it fun to triage a spreading field of
alien eggs with a flamethrower while the ones you miss hatch and come after you?**

Everything is generated at runtime from primitives, code-built materials and synthesised audio.
There are no imported assets, no packages beyond Unity's built-in modules, and nothing to wire
up by hand.

---

## 1. Opening and playing

1. Add `F:\Unity\Burninator` to Unity Hub (**Add → Add project from disk**).
2. Open it with **Unity 6** (any 6000.x). If Hub prompts to upgrade the editor version, accept —
   `ProjectSettings/ProjectVersion.txt` just says `6000.0.23f1`, nothing depends on that exact build.
3. Open `Assets/Scenes/Burninator.unity`.
4. Press **Play**, then choose **Single player** (or **Host** / **Join** — see `MULTIPLAYER.md`).

That's it. The scene contains exactly one object, `Burninator Bootstrap (TUNING LIVES HERE)`.
Everything else — arena, lighting, player, weapon, HUD, spawners — is constructed on `Awake`.

> **Co-op** is documented separately in **`MULTIPLAYER.md`**, including the one-time
> **Burninator → Bake Network Prefabs** step you need before hosting. Single player needs no setup
> and does not touch the netcode at all.

**Escape hatch:** if the scene file ever fails to open, create a new empty scene and press Play.
A `[RuntimeInitializeOnLoadMethod]` in `ArenaBootstrap` will build the prototype in any scene that
does not already contain the component.

### Two settings worth checking on first open

Because the project ships without a `ProjectSettings.asset` (Unity generates a correct one for your
exact editor version, which is safer than me guessing the format), two defaults may want changing:

- **Edit → Project Settings → Player → Other Settings → Color Space → Linear.** Gamma is playable
  but the dark room and the flame read noticeably better in Linear.
- **Active Input Handling** must be `Input Manager (Old)` or `Both`. That is the default for a
  template-less project, so it should already be correct. The prototype uses the legacy
  `Input.GetKey` API deliberately — no Input System package dependency.

---

## 2. Controls

| Input | Action |
|---|---|
| `W A S D` / arrow keys / numpad / analog stick | Move |
| `Mouse` | Look |
| `Left Mouse` | Fire flamethrower (hold) |
| `Right Mouse` | Throw frag grenade (costs 25 fuel) |
| `Shift` | Sprint |
| `Space` | Jump |
| `Esc` | Release / recapture the cursor |
| `R` | Restart (on the victory or defeat screen; host only in co-op) |

### Unusual keyboards and gaming keypads

Movement reads Unity's `Horizontal`/`Vertical` axes **and** explicit key lists, so WASD, the arrow
keys, the numpad and any analog stick all work out of the box. Sprint also accepts `Ctrl` and jump
also accepts `Alt`, which are where left-handed keypads usually put their thumb buttons.

If a device sends something else entirely, you don't need to touch code: select the **Player**
object at runtime (or edit the defaults on `FirstPersonController`) and add the KeyCode to
`Forward / Back / Left / Right / Sprint / Jump Keys` in the Inspector.

**Razer Tartarus V2 specifically:** its 8-way thumbpad is a digital D-pad that sends *keystrokes* —
it presents to Windows as a keyboard, not a gamepad, so there's no analog axis to read. Whatever
Razer Synapse has the thumbpad mapped to is what the game sees. The defaults above cover the two
common mappings (arrows and WASD); if his profile uses something else, either remap it in Synapse
or add those KeyCodes in the Inspector.

Debug hotkeys (shown in the HUD corner, disable via `Enable Debug Keys` on the bootstrap):

| Key | Action |
|---|---|
| `F1` | Spawn a test egg 4 m in front of you |
| `F2` | Immediately hatch the nearest egg |
| `F3` | Refill fuel instantly |
| `F4` | Kill all creatures |
| `F5` | Toggle egg spawning on/off |

---

## 3. Implemented systems

**Flamethrower.** `OverlapSphere` → cone-angle filter → line-of-sight raycast. Damage falls off
toward the edge of the cone and toward maximum range. Feedback: looping cone particle jet, flickering
point light at the nozzle, ember bursts at each impact point, sustained camera rumble while firing,
a camera punch on every ignition, weapon-model recoil and vibration, and a synthesised
start/loop/stop audio chain plus a dry sputter when the tank runs out.

**The line-of-sight check deliberately ignores other burnables.** Only world geometry blocks flame,
so one sweep across a cluster cooks every egg in it. That is the mechanic the prototype exists to test.

**Burn model (`Burnable`, shared by eggs and creatures).** Three stages: heat accumulates while the
flame is on target and bleeds off when it leaves; crossing the threshold *ignites*; ignited targets
take damage-over-time for a while with no further contact. Eggs and creatures genuinely share all of
this, which is why the abstraction earns its place.

**Eggs.** Incubation clock, health, heat, five states. Readability work: pulse that speeds up and
deepens as hatching approaches, emissive that goes red-alarm near hatch and orange under flame,
albedo that chars toward black as health drops, jitter when panicking or being cooked, body fire
particles when burning, a billboarded world-space incubation bar that shifts green → yellow → red,
a burst and charred shell on destruction, and a shell + screech on hatching.

**Setting an egg on fire stops its incubation clock** (`Burning Pauses Incubation`). Committing to a
target buys time even if you have to break off — this is a tuning lever worth flipping during testing.

**Creatures.** Spawn from hatched eggs, walk at the player with two-whisker obstacle steering (no
NavMesh), bite on a cooldown. They flash and glow when flamed, catch fire, stagger to ~55% speed
while burning, and leave a husk.

**Fuel.** Distance-check refill pad, not a trigger volume. Refill only progresses while you are inside
the ring and *not* firing. The pad and pillar pulse green and audibly hiss while filling.

**Escalation.** Spawn interval lerps 7 s → 3.2 s and incubation times scale to 60% across the match.
Fixed spawn points with randomised selection, occupancy checks, and a minimum distance from the player.
The first three eggs are forced into one tight cluster so the sweep opportunity shows up immediately.

**Zone flow.** Survive a 90 s containment shift, then destroy the Queen Egg. Clearing a Queen
refuels the player, restores 30% health, shifts the arena lighting, and descends to the next zone.
Clear three zones to win. Death at 0 HP loses. `R` restarts by tearing down and rebuilding the
runtime root — no scene reload, no editor restart.

**Enemy variants.** Zone 1 establishes the standard Drone. Zone 2 introduces red Skitterer eggs,
which hatch quickly into fast, fragile attackers. Zone 3 adds blue Tank eggs and slow, durable,
hard-to-ignite spiders. Egg silhouette, pulse speed, color, incubation, health and hatchling behavior
all identify the incoming threat before it hatches.

**Final purge.** At the end of each zone a giant Queen Egg appears in the arena centre, normal
spawning stops, and three purple Nurse Eggs feed its accelerated hatch timer. Destroying every nurse
opens the Queen shell for a ten-second damage phase. The Queen telegraphs ceiling drops before adding
typed brood around the room. If its timer completes, the encounter enters a survivable desperation
phase: the shell stays exposed and Tank guards arrive, but the perfect-containment result is lost.

**HUD.** IMGUI (`OnGUI`), zero assets, no TextMeshPro font dependency. Health bar, fuel bar with a
low-fuel pulse and dry-tank warning, containment timer, active-egg / creature / destroyed / hatched
counters, a **"next hatch in X.Xs"** triage readout, crosshair that opens up while firing, damage
vignette, refuelling prompt, and victory/defeat panels with the full stat breakdown.

**Arcade score.** Eggs, creatures, Queens, perfect pre-hatch containment and survival time award
points; hatches deduct points. Qualifying runs accept three-letter initials and enter the shared
Firebase top-10. If Firebase is unreachable, the game falls back to a local `PlayerPrefs` table,
including in WebGL through the browser's site data.

### WebGL build

Install **WebGL Build Support** for this editor version through Unity Hub, then use
**Burninator → Build WebGL**. The reproducible build script writes the ignored output to
`Builds/WebGL`. Browser builds intentionally show only single-player: click **PLAY** to satisfy the
browser's audio permission and capture the mouse; press `Esc` to release it.

The global board uses the `spider-board` Firebase Realtime Database. Rules are in
`database.rules.json`: scores are publicly readable, append-only, and schema/range validated.
Redeploy rule changes with `firebase deploy --only database --project spider-board`. This is
appropriate prototype protection, not cheat prevention; a competitive release needs trusted
server-side score calculation or replay validation.

---

## 4. Scripts

| Script | Role |
|---|---|
| `ArenaBootstrap.cs` | **The tuning panel.** Builds the entire prototype at runtime; owns every dial. |
| `Burnable.cs` | Abstract heat → ignition → burn → death model shared by eggs and creatures. |
| `EggController.cs` | Incubation clock, all egg readability, hatch and destruction events. |
| `CreatureController.cs` | Pursuit, steering, biting, flame reactions. |
| `EggSpawner.cs` | Population, pacing, escalation curve, spawn point selection. |
| `FlamethrowerController.cs` | Cone detection, damage, fuel, and all weapon feel. |
| `FuelStation.cs` | Refill pad and its feedback. |
| `FirstPersonController.cs` | CharacterController FPS rig, legacy input. |
| `PlayerHealth.cs` | Health, invulnerability window, damage feedback. |
| `GameManager.cs` | Match state, counters, win/lose, restart. |
| `PrototypeHUD.cs` | IMGUI HUD and end panels. |
| `SimpleCameraShake.cs` | Additive rumble + one-shot kick channels. |
| `WorldBar.cs` | Billboarded two-quad progress bar. |
| `DebugTools.cs` | F1–F5 testing hotkeys. |
| `Grenade.cs` | Frag projectile: fuse, bounce, radial damage with falloff and line of sight. |
| `GrenadeThrower.cs` | Right-mouse throw, fuel cost, cooldown. |
| `NetState.cs` | The gameplay↔network seam. Contains no netcode types by design. |
| `Net/*.cs` | The multiplayer layer. Deleting this folder reverts to single player. |
| `ProtoArt.cs` | Generated materials, textures, particle systems, primitive helper. |
| `ProtoAudio.cs` | Ten synthesised AudioClips (flame loop, ignite, sputter, refill, pop, hatch, hurt, death, stingers). |

---

## 5. Scene hierarchy

Authored scene:

```
Burninator.unity
└── Burninator Bootstrap (TUNING LIVES HERE)   [ArenaBootstrap]
```

Built at runtime under `_Burninator_Runtime` (which also carries `GameManager`):

```
_Burninator_Runtime                    [GameManager]
├── _Debris                            (charred shells, husks, one-shot audio, detached bursts)
├── Arena                              floor, 4 walls, 12 crates/pillars
├── Lighting                           dim directional key + 4 cold point lamps
├── Player                             [CharacterController, FirstPersonController,
│   │                                   PlayerHealth, FlamethrowerController, DebugTools]
│   └── LookPivot                      (pitched by mouse look)
│       └── PlayerCamera               [Camera, AudioListener, SimpleCameraShake]
│           ├── WeaponRoot             weapon model + pilot light (recoils)
│           └── Nozzle                 flame origin, flame jet, nozzle light
├── FuelStation                        [FuelStation]  pad, ring posts, pillar, light
├── EggSpawner                         [EggSpawner] + 21 spawn point transforms
├── Eggs                               spawned eggs
└── PrototypeHUD                       [PrototypeHUD]
```

Arena is 40 × 40 m. Player starts at `(0, -15)` facing +Z; the fuel station sits at `(11, 9)`,
diagonally opposite, so refuelling is a real commitment. There are 21 spawn points: four tight
3-egg clusters at `(-11,-3)`, `(5,2)`, `(-4,12)`, `(12,-7)`, plus nine scattered singles.

---

## 6. First tuning pass (defaults on `ArenaBootstrap`)

**Flamethrower** — range `6 m`, cone half-angle `25°`, damage `40/s`, edge multiplier `0.6`,
max-range multiplier `0.7`, fuel capacity `100`, usage `12/s` (≈8.3 s of continuous fire),
refill `2 s`, fire rumble `0.45`, ignite kick `0.35`, weapon recoil `0.045 m`.

**Eggs** — health `100`, ignite after `1 s` of flame, burn duration `2 s`, burn damage `20/s`,
burning pauses incubation `true`. 40 dps × 2.5 s = 100, so ~2.5 s of held flame destroys an egg;
ignition alone at 1 s does 40 damage and the 2 s DoT adds another 40, meaning **ignite-and-move-on
costs 80 of 100 health** — you have to come back, or commit a little longer. That tension is the
main thing to feel out.

**Population** — start `6` eggs (3 forced into one cluster), cap `12`, spawn interval `7 s → 3.2 s`,
incubation `12–25 s` scaling to `×0.6` by match end, minimum spawn distance from player `7 m`.

**Creatures** — health `50`, speed `3.5 m/s`, attack range `1.25 m`, damage `10`, interval `1 s`,
ignite after `0.7 s`, burn `2 s` at `20/s`, burning speed multiplier `0.55`.

**Player** — health `100`, walk `4.5 m/s`, sprint `7.2 m/s`, mouse sensitivity `2.2`, jump `1.0 m`,
post-hit invulnerability `0.35 s`.

**Grenades** — fuel cost `25` (≈2 s of flame), cooldown `0.7 s`, fuse `1.6 s`, blast radius `5 m`,
centre damage `120`, edge damage `25%` of centre, throw speed `13 m/s` with `2.6` upward arc,
friendly fire **on** at `0.6×` against players.

Note the deliberate tension: `120` centre damage against `100` egg health means a well-placed
grenade deletes a whole cluster outright — but `25` fuel is two seconds of flamethrower you no
longer have, and at `0.6×` a centred blast does `72` to you. The blast radius is a spatial decision,
not a free button.

**Run** — three `90 s` containment zones, each followed by a Queen purge.

Note the speed relationship: creatures (3.5) are slower than walking (4.5), so a single one is
never a crisis — three converging while your tank is dry is. If that reads as too soft, raise
creature speed to `4.8` so they outrun a walking player but not a sprinting one.

---

## 7. Known limitations

- **Single player and grenades compiled clean** on 6000.4.6f1 (verified via
  `Library/ScriptAssemblies/Assembly-CSharp.dll` and zero `error CS` entries in the import logs).
- **The multiplayer layer is unverified.** I have no Unity instance and no way to run two
  connected clients. It is statically cross-checked, but netcode fails at runtime in ways static
  analysis cannot catch. Treat `Assets/Scripts/Net/` as a scaffold needing a shakedown pass —
  `MULTIPLAYER.md` section 4 lists the likely failure points in order of suspicion.
- **Emissive materials do not bloom.** There is no post-processing package, so "glow" is carried by
  real point lights instead. Adding URP + bloom would make ignition dramatically more satisfying —
  it is the single highest-value visual upgrade, and deliberately out of scope here.
- **Runtime-built scene.** You tune via the bootstrap Inspector before pressing Play, or via the
  spawned components during Play (those changes are lost on stop, which is usually what you want).
  You cannot drag crates around in the Scene view; edit the coordinates in `ArenaBootstrap.BuildArena`.
- **No object pooling.** Eggs, creatures and one-shot audio objects are allocated and destroyed.
  Fine at these counts; would need attention if egg caps rose a lot.
- **Creature steering is two whisker casts.** They will occasionally scrape along a crate before
  finding their way around. Acceptable in an open arena; not a pathfinder.
- **Synthesised audio is crude.** It exists so the flamethrower has weight, not to sound good.
- **Gamma color space by default** (see section 1).
- **No heat distortion.** It was not "extremely easy" without a render pipeline, so it was skipped.
- **No menus, save data, or progression**, by design.

---

## 8. Three experiments for finding out whether this is fun

**Experiment 1 — Does ignition need to be a commitment?**
Set `Egg Burn Duration` to `2.5` and `Egg Burn Damage Per Second` to `40`. Now ignition alone kills
an egg, and the loop becomes "tag everything, never linger." Play a full match, then set them back to
`2` / `20` (where ignition does 80 of 100 damage and you must return or commit) and play another.
*What you are looking for:* whether the fun lives in fast sweeping triage or in the tension of
choosing which egg to actually finish. These produce very different games and you cannot have both.

**Experiment 2 — Is the cluster payoff real?**
Set `Flame Cone Angle` to `12` and play a match, then set it to `40` and play another. A narrow cone
makes clusters a precision reward; a wide one makes them free. Watch whether you actively reposition
to line up three eggs, or just point at whatever is closest.
*What you are looking for:* if you never once move to find a sweep angle, the cluster idea is not
carrying the design and the prototype's core premise needs rethinking rather than retuning.

**Experiment 3 — Is fuel making decisions, or just interrupting?**
Play a match at `Fuel Per Second = 12`, then one at `20` (5 s of fire), then one at `6` (16.6 s).
*What you are looking for:* the version where you find yourself thinking *"I have enough for that
cluster or that pair, not both."* If low fuel just means annoying walks to the pad, the answer is
probably a second station or a slow passive regen rather than a bigger tank — the run to refuel
should be a risk you chose to take, not a chore the timer imposed.

A note on reading the results: the prototype is doing its job if you can answer these after three
matches. If you find yourself unable to tell — if every match blurs — the problem is readability,
not balance, and the fix is in the feedback moments rather than the numbers.
