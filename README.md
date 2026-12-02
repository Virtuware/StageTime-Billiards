# StageTime Billiards

A networked pool and billiards table for StageTime worlds. Players can play American 8-ball and 9-ball,
Japanese and Korean 4-ball, and three-cushion carom, alone (practice) or with up to four players in two teams. VR
players hold the cue with both hands; desktop, gamepad and phone players aim from an overhead camera. You can put
several tables in one world, and each table plays its own game.

Ported from [VRCBilliards: Community Edition](https://github.com/VRCBilliards/vrcbce) (VRCBCE) 1.6, MIT. Please
credit **"VRCBilliards"** in your world (see [Credits and licence](#credits-and-licence)).

## Requirements

- Unity 6000.3 with URP, set up by **StageTime SDK → Build Window → Check / Fix Project Setup**.
- **StageTime World SDK 0.5.0** (`com.stagetime.sdk`). The table uses 0.5 APIs (LineRenderer, MeshFilter,
  STParticles, STPhysics.RaycastAll, StageTimeInput.deviceClass), and the world needs a StageTime app that runs SDK 0.5
  scripts.
- TextMesh Pro Essential Resources. Fix Project Setup imports them.

## Install

Install the SDK first. Get `com.stagetime.sdk-0.5.0.tgz` from the **Creator** tab of your StageTime account and add it
with **Package Manager → + → Install package from tarball**. Then add the table in one of these ways:

- **Git URL** (needs Git on your PATH). In **Package Manager → + → Install package from git URL**, enter:

  ```text
  https://github.com/Virtuware/StageTime-Billiards.git#v0.1.0
  ```

  To update later, remove the package and add it again with the newer version tag.

- **Tarball.** Download `com.stagetime.billiards-0.1.0.tgz` from the
  [Releases](https://github.com/Virtuware/StageTime-Billiards/releases) page and add it with **Install package from
  tarball**. Keep the file where it is: the project refers to it by path.

The package depends on `com.stagetime.sdk` 0.5.0. No registry hosts the SDK, so if the SDK isn't installed already,
Package Manager reports the dependency as missing.

**Samples → Demo Scene** in the package's Package Manager page imports a small world with two tables.

## Add a table

1. Drag **Packages/StageTime Billiards/Prefabs/BilliardsTable** under your world's `STWorld` root.
2. Leave the table at scale 1. You can move and rotate it, and it can stand on a moving platform. The table is about
   2.5 × 1.6 m, with the cloth at 0.865 m. Leave about 1.5 m clear on every side for the cues.
3. Build and test from the Build Window. Press Play to try it in the local preview: the table and the menu work, but
   pickups don't (see [Known limitations](#known-limitations)).

**Several tables.** Add more prefab instances. Each table keeps its own game, players, cues, camera, HUD, menu and
synced state. Nothing is shared between tables and nothing is static, so tables never affect each other. Each table
uses 53 of its 96 synced words, and each of its two cues' second grips uses 4. Before adding more than a few tables,
read [Performance](#performance).

**Don't** unpack the prefab or rename its children. The scripts find their objects through references set in the
prefab. Don't change the layers either: the guideline ray and the pocket physics rely on them.

**Walking into the table.** The table's solid colliders (body, rails, pockets) and its balls are on layer 17,
StageTime's **Walkthrough** layer: players walk into the table, while balls, pickups, lasers and the guideline still
hit it. The cue ball moves to Default while it flies off the table, so it can bonk a player, and back to 17
afterwards. Fix Project Setup names layer 17 "Walkthrough"; the name doesn't matter, only the number. Walkthrough
needs a world built with SDK 0.5.0 or later.

## What you can configure

Select the table root (`BilliardsTable` component) unless stated otherwise.

| Field | Default | What it does |
|---|---|---|
| Intro Animation Length | 2 | Seconds of the balls dropping in when a game starts (0 = none) |
| Score Needed To Win Carom | 10 | Points to win the carom modes (10 to 50) |
| Fake Ball Shadows | on | The blob shadows under the balls. Turn them off if your world has real-time shadows |
| Table Blue / Orange / Red / White / Yellow / Light Blue / Black | VRCBCE's | HDR colours of the rail light strip and cues for each team and state |
| Marker OK / Not OK | green / red | Colour of the ball-in-hand marker when the ball can or can't be placed |
| Grip Colour Active / Inactive | blue / grey | Cue grip colour for the team whose turn it is |
| Hit Haptic Amplitude | 0.6 | Strength of the VR controller pulse when a cue strikes (0 = none) |
| Debug Checks | on | Logs an error if the table sends a snapshot while object balls still move. Leave it on |
| Enable Logging | off | Logs the table's state changes |
| Table Dimensions, Simulation | VRCBCE's | Physics constants tuned for this table model. Don't change them |

On `VRCBCE Menu (M.O.O.N)` (`BilliardsMenu`), every text the menu shows is a field: the game mode names, "Guideline
On/Off", "Teams: YES/NO", "No Limit", "Open Slot", the reset reason texts and the win text. Translate them there. On
`Core Table Code/Desktop Camera` (`BilliardsDesktopView`), the HUD's status lines and the control hints for keyboard,
gamepad and touch are fields too. The cue grips (`BilliardsCue`) have the use prompts "Aim shot" (desktop) and "Arm
shot" (VR).

Players set these in the table's menu: game mode, guideline on or off, teams, and a shot clock (none, or 5 to 60 s).

## Playing

Press the table's button to open the menu (a lock icon when the table is locked). Pick a mode and sign up in a player
slot; player 1 presses Start. With one player signed up, the game is practice and that player plays every turn. With
teams on, players 1 and 3 are team 1, and 2 and 4 are team 2.

| | VR | Desktop (keyboard and mouse) | Gamepad | Phone (touch) |
|---|---|---|---|---|
| Take a cue | Grab the cue's butt grip | Left mouse on a grip | Grab (left shoulder) | Tap the grip |
| Hold it two-handed | Grab the second grip with the other hand | – | – | – |
| Aim | Move the cue with both hands | Open the view (Use or F), then mouse or arrow keys | Open the view (right or left trigger), then right stick | Open the view (action button), then swipe |
| Tilt the cue | Raise the butt | Mouse up/down, Up/Down | Right stick | Swipe |
| Spin (strike point) | Where the tip meets the ball | W A S D | Left stick | Move stick |
| Shoot | Hold the trigger on the butt hand (arms the cue, which then slides only along its line) and push through the ball | Hold left mouse, release | Hold right trigger, release | Hold the action button, release |
| Bridge (lock the aim point) | Hold the trigger on the front hand | – | – | – |
| Ball in hand | Grab the marker over the cue ball, move it, let go | In the view: W A S D or mouse, then left mouse | Sticks, then right trigger | Move stick or swipe, then the action button |
| Leave the view | – | Space or F | Y or left trigger | Jump button |
| Drop the cue | Let go | Right mouse | B | Drop button |

Desktop and phone players can open the view only when they hold a cue and stand near the table. On their turn the
camera looks down the cue. Otherwise it looks down on the table from above. The view's HUD shows the shot power, cue
tilt, spin and the controls for the current input method.

A team's cue can be held only by that team's players (both cues in practice). Spectators can't hold a cue. When a game
ends, both cues go back to the table.

## Game modes

The rules are VRCBCE 1.6's, unchanged. Where they differ from real-world rules, the table does what VRCBCE does.

| Mode | Summary |
|---|---|
| American 8-ball | The breaker has ball in hand behind the head string. The table stays open until a player pockets a ball, which assigns groups. Pot your group, then the 8. Fouls: no ball hit, the 8 or the wrong group hit first, a scratch, the cue ball off the table. After a foul the next player has ball in hand anywhere. The 8 on the break, or before your group is cleared, loses. |
| American 9-ball | Hit the lowest-numbered ball first. Any ball pocketed lets you continue. The 9 in on a legal shot wins, even on the break. Not hitting the lowest ball first is a foul (ball in hand anywhere). |
| Japanese 4-ball | Carom, no pockets. Hitting two different balls with your cue ball scores 1, and a third scores another point. Scoring lets you continue. First to the target score (10) wins. |
| Korean 4-ball | Carom. Hitting both reds scores 1. Touching the opponent's cue ball costs a point and ends the turn. |
| Three-cushion carom | Hit both other balls, with at least three cushions before the second, for 1 point. |

VRCBCE doesn't have these rules, so neither does the table: a legal-break rule (four rails or a pocketed ball), the
rail-after-contact foul, push-out, three fouls in a row, respotting the 8 or the 9, and rotation within a team.

## Performance

The ball physics runs in the table's script, at VRCBCE's fixed 12.5 ms step, so cost grows with the number of tables
that have moving balls. These figures are measured gas (Wasm instructions; the runtime stops any script call that uses
more than 200,000) for one table and all its scripts per frame:

| State | Gas per frame, one table |
|---|---|
| In the menus, nobody playing | about 380 |
| In a game, balls at rest | about 1,900 (3,200 while a player aims at the cue ball) |
| During a break (all 16 balls moving), 72 fps | 13,000 on average, 27,000 at most |
| A long frame on Quest (0.05 s cap: 4 physics steps) | at most 56,000 (28% of the cap) |
| A long frame on desktop (0.1 s cap: 7 steps) | at most 97,000 (49% of the cap) |

Each table runs in its own script call, so tables never add up towards the 200,000 cap. A break settles in about
7 seconds (about 530 physics steps).

**Guideline: up to 4 tables per world on Quest, up to 8 on PC.** That estimate assumes about 70 ns per gas step on
Quest (3 times the Unity Editor's measured 23 ns), so a table costs about 0.03 ms in its menus, 0.15 to 0.25 ms in a game
at rest and about 1 ms while its balls roll. Four Quest tables with one break at a time stay at about 2 ms of script
time a frame. If your world runs other heavy scripts, use fewer. The table hasn't been measured on a Quest yet, so
treat these numbers as a starting point and test your world on a headset.

Other limits the table counts towards: each table copies about 40 renderer materials (1,024 per world), and casts one
physics ray a frame while a player aims (256 per world).

## Known limitations

- **Local preview:** it has no pickups, so you can't take a cue in Play Mode (switch its input method on the scene's
  local preview object to check the HUD prompts). Use Build & Test to play.
- **No realtime reflection probe** on the table (not in the script API yet). VRCBCE rendered one.
- **No custom ball colours.** The M.O.O.N table VRCBCE ships doesn't have them either.
- **Late join while balls roll:** the joining player sees the shot replayed from the strike, then the balls jump to
  their final places when the shooter's result arrives. VRCBCE does the same.

### Changes from VRCBCE

- Keys: Esc (StageTime's menu) became Jump (Space), and E became F.
- Desktop and phone players can place the cue ball from the view. In VRCBCE they had to drag the marker with the mouse.
- VR cue strike speed uses the frame time and is capped at 20 m/s.
- A reset on team 2's turn ends the game; VRCBCE treated it as a turn change. A player who leaves in the menus loses
  their slot. A late joiner sees the current table, not a fresh rack.
- Each table colours its own grip materials. In VRCBCE, tables changed each other's grips.

## Troubleshooting

| Problem | Fix |
|---|---|
| Compile errors about `LineRenderer`, `STParticles`, `STPhysics` or `deviceClass` | Install StageTime World SDK 0.5.0 or later |
| Pink table or balls | Run Fix Project Setup; the project must use URP |
| Missing text or boxes instead of letters in the menu | Import TextMesh Pro Essential Resources (Fix Project Setup) |
| Nobody can take a cue | Cues work only during a game, and only for that team's players. Start a game first |
| The desktop view doesn't open | Hold a cue and stand near the table. VR players use the cue directly |
| The guideline doesn't stop at balls | Something at the table with its own collider blocks the ray. Keep the table's objects on their layers (Walkthrough and Default) |
| Players can't walk into the table | Rebuild the world with SDK 0.5.0 or later |
| Balls jump on another player's screen | That player joined while the balls were rolling. They settle at the right places |
| The world drops frames when several tables break | Use fewer tables (see [Performance](#performance)) |

## Credits and licence

MIT, see [`LICENSE`](LICENSE). Based on **VRCBilliards: Community Edition** by the VRCBilliards team, Copyright (c)
2021 Hannah Giovanna Dawson, MIT. Credit "VRCBilliards" (or "VRCBCE Team") in worlds that use this table. VRCBCE
credits FairlySadPanda (lead programmer, networking), Table (design, optimisation), esnya (UI), M.O.O.N (the menu
used here), Ivylistar, Juice, akalink, Varneon, Xiexe, Silent, Floatharr and Synergiance (textures), Vowgan,
Legoman99573, Metaphira (the 1.6 physics is based on their "Pool Parlour" work) and harry_t (the original prefab and
physics).

Third-party assets and their licences (Calistoga font, OFL; Font Awesome icons, CC BY 4.0; Kenney UI, CC0):
[`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).

## Contents

| Folder | |
|---|---|
| `Prefabs/` | `BilliardsTable.prefab` |
| `Runtime/` | The StageTime scripts: `BilliardsTable`, `BilliardsMenu`, `BilliardsCue`, `BilliardsCueOffhand`, `BilliardsMarker`, `BilliardsCueBall`, `BilliardsDesktopView`, `BilliardsPlayerSensor` |
| `Art/` | Models, URP materials, the `STBilliards/Ghost Rim` shader, textures, sounds, fonts, animations |
| `Samples~/Demo Scene` | A world with two tables |
| `Documentation~/porting-notes.md` | Developer notes: what was ported, networking, the test harnesses and measurements |
| `Tools~/` | Editor scripts for developers (prefab wiring, sync and rules harness, performance harness) |
