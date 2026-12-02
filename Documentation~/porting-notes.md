# STBilliards porting notes (M2-M10)

What the VRCBCE prefab looked like, what M2 kept, and the Inspector values the scripts (M3+) need. The reference
upstream package is `Upstream~/com.vrcbilliards.vrcbce` (VRCBCE 1.6.0b3, git history on `master`).

## Source prefab and why

- **Table: the VRCBCE main table** (`Models/MainTable.fbx` + `Materials/Table-Main.mat`, the table of
  `InternalComponents/VRCBCE (Base).prefab`). It is the one every un-themed top-level prefab uses
  (`VRCBCE (akalink|esnya|M.O.O.N).prefab`); the others are themes (CottonFox, Metal, Sci-Fi, Substance, Vintage).
- **Menu skin: M.O.O.N** (top-level `VRCBCE (M.O.O.N).prefab`, menu `InternalComponents/VRCBCE Menu (M.O.O.N).prefab`).
  It is the only skin built from uGUI `Button`s on one world-space canvas (`PoolMenu.useUnityUI = true`), so each
  button's `onClick` maps one-to-one onto `STScriptData.SendCustomEvent` (allowed by the content policy) and gets
  desktop, mobile and VR pointer input from StageTime's world canvas support. The akalink and esnya skins use one
  collider + `ActivaterUdonEvent` (Udon `Interact`) per button (20 each), and akalink adds the colour panels; both
  would need a script per button. M.O.O.N needs only Calistoga (OFL), no commercial font.
- The prefab was built from `VRCBCE (M.O.O.N).prefab` by an Editor script: instantiate, unpack completely, remove
  the VRChat-only parts, save as `Prefabs/BilliardsTable.prefab`. Object names and hierarchy are unchanged except as
  listed below, so M3 can wire the references by path.

## Changes from the VRCBCE hierarchy

| Change | Detail |
|---|---|
| Root renamed | `VRCBCE (M.O.O.N)` → `BilliardsTable` (root AudioSource kept). |
| Removed objects | `Core Table Code/Desktop UI` (VRChat desktop camera + screen UI, used the commercial TTNorms font), `Screenspace UI` (VRChat desktop prompt), `Slogger` (OSC logger). Desktop/mobile input is redesigned in M5 (`Core Table Code/Desktop Camera`). |
| Removed components | 61 missing scripts (UdonBehaviours, U# proxies, `VRC_Pickup`, `VRCUiShape`, ...), 16 `PositionConstraint` (ball shadows followed their balls) and 1 `RotationConstraint` (black ball shadow): constraints are not in the SDK allowlist, so M3 moves the shadows itself. The `Animator` on `Main Menu` (its controller GUID `214ae8b7…` was never in the VRCBCE repo). |
| Balls moved | The 16 balls moved from `Core Table Code/` to `Core Table Code/Table Surface/` (identity transform, so positions are unchanged). |
| Button events cleared | The 16 `onClick` calls targeted UdonBehaviours (table below). M3 adds them back as `STScriptData.SendCustomEvent`. |
| Collider renderers | `Core Table Code/table collider/table_col.*` lost MeshRenderer/MeshFilter (built-in Default-Material); the MeshColliders stay. |
| Layers | VRChat layers 13 (Pickup: grips, marker), 17 (Walkthrough: balls, table, colliders, Main Menu) and 18 (MirrorReflection: LocalPlayerSensor, BallsQualitySwitcher) → Default. UI (5) kept. StageTime remaps custom layers to Default anyway. `ShotGuideController.tableLayers` was layer 17 (mask 131072): use a collider list or a dedicated check instead. |
| Materials | Rebuilt for URP in place (same GUIDs), see below. |

Kept as in VRCBCE: active states (`Main Menu`, `marker`, `Guideline`, `guide_display`, `table collider`, `Table_Probe`,
`4ball_fillers`, `Score Canvas Mirror`, `Reset Table Button` start inactive), kinematic Rigidbodies on balls (gravity
on), grips and marker (gravity off), sphere/box colliders, 16+1 audio sources (priority 128, 3D), particle systems
`Plus` / `Minus`, world-space canvases.

## Hierarchy (BilliardsTable.prefab)

```
BilliardsTable                         AudioSource (PoolStateManager's own, unused clip)
  Core Table Code                      y = 0.865 (cloth height); PoolStateManager's table space
    Shadows                            y = -0.0225, scale 0.15
      Cue Ball Shadow, Black Ball Shadow, Ball 1..7, 9..15 Shadow   quad, ContactShadow
    guide/topspin/guide_display (off)  quad, CueGuideline, MeshCollider
    guide/Guideline (off)              LineRenderer, CueGuideline   (ShotGuideController)
    Table Surface                      tableSurface
      Cue Ball (bonk AudioSource, BilliardsCueBall), Black Ball, ball01..07, ball09..15   sphere colliders, kinematic RB
    dev-hit                            debug hit point, CueHit
    Team 1 Cue Parent/Team 1 Cue Mesh/Team 1 Cue Tip      cue.fbx, Cue
    Team 1 Main Grip/Team 1 Offhand Grip                  icosphere, CueGripColor, STPickup (BilliardsCue / BilliardsCueOffhand)
    Team 2 Cue Parent/Team 2 Cue Mesh/Team 2 Cue Tip      cue.fbx, Cue2
    Team 2 Main Grip/Team 2 Offhand Grip                  icosphere, CueGrip, STPickup (BilliardsCue / BilliardsCueOffhand)
    marker (off)                       cue-ball placement handle, Marker, STPickup (BilliardsMarker)
    9ball_target                       9-ball label, 4-9BallUI
    table collider (off)/table_col.*   MeshColliders (legacy rail colliders)
    Table_Probe (off)                  ReflectionProbe
    AudioPool/Audio Source-00..15      pooled hit sounds
    CueHitSource                       cue tip sound
    SunkBallBasePosition               sunk-ball rack
    Plus, Minus                        +1/-1 particles (4-ball)
    BallsQualitySwitcher               trigger box (PoolTableBallsSwitcher)
    Desktop Camera                     STCamera, BilliardsDesktopView (M5; VRCBCE Desktop UI/desktop_camera)
      Desktop HUD (off)                Screen Space canvas (HUD): Safe Area/ Shot Power, Cue Tilt, Spin/Spin Dot, Status, Controls
  Table Mesh
    4ball_fillers (off)                pocket blockers for carom
    table                              MainTable mesh + MeshCollider, Table-Main
    Colliders/Middlebox Front|Back, Cornerbox Front-Left|Front-Right|Back-Left|Back-Right/{Back,Top,Right,Left}
  LocalPlayerSensor                    trigger box (TriggerEventTriggerer)
  UI Toggle/Canvas/Image               interact button that toggles the menu (InteractToggle)
  VRCBCE Menu (M.O.O.N)                (PoolMenu)
    Main Menu (off)                    world canvas, the config menu (UIAnimationManager)
    In-Game UI Canvas/LookAtHead/{Timer Circle, Winnerinfo, Timer Text}   (LookAtHead)
    Score Canvas, Score Canvas Mirror (off), Info Canvas
    Enable Table Button/Canvas/Image   interact button (_UnlockTable)
    Reset Table Button (off)/Canvas/Image   interact button (_EndGame)
```

## PoolStateManager (on the root) — Inspector values

Paths are relative to `BilliardsTable`; balls are now under `Core Table Code/Table Surface/`.

| Field | Value |
|---|---|
| tableWidth / tableHeight (half extents of the cloth, m) | 1.1 / 0.64 |
| cornerPocket / middlePocket | (1.135, 0, 0.685) / (0, 0, 0.72) |
| pocketOuterRadius / pocketInnerRadius | 0.11 / 0.078 |
| ballDiameter | 0.06 |
| SPOT_POSITION_X / SPOT_CAROM_X | 0.5334 / 0.8001 |
| BALL_PL_X / BALL_PL_Y (rack spacing) | 0.03 / 0.051961523 |
| fakeBallShadows / tableModelHasRails | true / false |
| introAnimationLength | 2 |
| scoreNeededToWinCarom | 10 |
| desktopAngleIncrement | 15 |
| MAX_SIMULATION_TIME_PER_FRAME / TIME_PER_STEP | 0.1 / 0.0125 |
| EARTH_GRAVITY / MASS_OF_BALL | 9.80665 / 0.165 |
| CONTACT_POINT | (0, -0.03, 0) |
| tableBlue / tableOrange / tableRed / tableWhite (HDR) | (0, 0.5, 1.5) / (1.5, 0.5, 0) / (2.4, 0, 0) / (2, 2, 2) |
| tableBlack / tableYellow / tableLightBlue | (0.01, 0.01, 0.01) / (1.498, 0.753, 0) / (0.447, 0.902, 1.498) |
| markerOK / markerNotOK | (0, 1, 0) / (1, 0, 0) |
| gripColourActive / gripColourInactive | (0, 0.5, 1.1) / (0.34, 0.34, 0.34) |
| fabricGray / fabricBlue / fabricGreen | (0.3, 0.3, 0.3) / (0.1, 0.6, 1) / (0.15, 0.75, 0.3) |
| ballCustomColours | false (blue/orange team sliders: none) |
| uniformTableColour / uniformCueColour | `_EmissionColor` (URP Lit uses the same name) |
| uniformMarkerColour | `_Color` (Ghost Rim keeps `_Color`) |
| uniformBallColour / uniformBallFloat / ballMaskToggle | `_BallColour` / `_CustomColor` / `_Turnoff` (colour-mask shader, not ported: see Materials) |
| sets (ball textures; VRCBCE sets `_MainTex`, now `_BaseMap`) | [0] Balls-BlueOrange (8-ball), [1] Balls-PinkGreen, [2] Balls-4Ball (4-ball, 3-cushion), [3] Balls-Multi (9-ball) |
| cueGrips | [0] CueGripColor, [1] CueGrip |
| cueballMeshes | balls_all.fbx `Ball_00`, `Ball_00_1`; nineBall: `Ball_9` |
| introSfx / sinkSfx / foulSfx / newTurnSfx / hitBallSfx | intro / sink_hs / foul / newturn / cue_hit01 |
| successSfx / winnerSfx / pointMadeSfx | point_4ball (all three) |
| hitsSfx | hit01..hit05 |
| ballTransforms / ballRenderers (order) | Cue Ball, Black Ball, ball01..ball07, ball09..ball15 |
| ballShadowPosConstraints (now plain transforms) | Shadows/Cue Ball Shadow, Black Ball Shadow, Ball 1..7, Ball 9..15 Shadow |
| poolCues / playerTotems | Team 1 Main Grip, Team 2 Main Grip |
| cueTips | Team 1/2 Cue Parent/Team n Cue Mesh/Team n Cue Tip |
| cueRenderObjs | Team 1/2 Cue Parent/Team n Cue Mesh |
| desktopCueParents | Team 1 Cue Parent, Team 2 Cue Parent |
| tableSurface / sunkBallsPositionRoot / shadows | Core Table Code/Table Surface, …/SunkBallBasePosition, …/Shadows |
| plusOneParticleSystem / minusOneParticleSystem | Core Table Code/Plus, Core Table Code/Minus |
| guideline | Core Table Code/guide/Guideline |
| devhit / marker / marker9ball | dev-hit / marker / 9ball_target |
| pocketBlockers / tableRenderer | Table Mesh/4ball_fillers / Table Mesh/table |
| audioSourcePoolContainer / cueTipSrc | Core Table Code/AudioPool / Core Table Code/CueHitSource |
| tableReflection | Core Table Code/Table_Probe |
| cueBallController | Cue Ball (CueBallOffTableController) |
| poolMenu | VRCBCE Menu (M.O.O.N) |
| pancakeUI, slogger, desktopHitPosition, desktopBase, tiltAmount, powerBar, topBar | removed with Desktop UI / Screenspace UI / Slogger |

## Other scripts

| Script (object) | Values |
|---|---|
| PoolCue (Team 1 Main Grip / Team 2 Main Grip) | otherHand: Team n Offhand Grip (PoolOtherHand); cueParent: Team n Cue Parent; poolStateManager: root; tableIsActive false |
| PoolOtherHand (Team n Offhand Grip) | no fields; local offset 0.549 m along the cue from the main grip |
| CueBallOffTableController (Cue Ball) | source: Cue Ball AudioSource (bonk); body: Cue Ball Rigidbody; requiredVelocity 0.1; layerToCollideWithWhenOffTable 0 |
| ShotGuideController (guide/Guideline) | tableLayers: layer 17 (Walkthrough); maxLengthOfLine 2 |
| PoolPositioner (marker) | gameStateManager: root |
| PoolTableBallsSwitcher (BallsQualitySwitcher) | balls: the 16 ball MeshFilters; ballHQ: balls_all.fbx Ball_00, Ball_8, Ball_1..7, Ball_9..12, Ball_13..15; ballLQ: the matching balls_opt.fbx meshes; questLowQualityOnly false, defaultsHighQualityOnPC true, defaultsLowQualityOnQuest true |
| TriggerEventTriggerer (LocalPlayerSensor) | behaviour: root; onEnterEvent `_LocalPlayerEnteredAreaNearTable`; onLeftEvent `_LocalPlayerLeftAreaNearTable` |
| InteractToggle (UI Toggle) | toggleObjects: [VRCBCE Menu (M.O.O.N)] (Interact toggles the whole menu on/off) |
| LookAtHead (In-Game UI Canvas/LookAtHead) | lerp 0.5 |
| UIAnimationManager (Main Menu) | poolMenu: menu root; uiGuideToggle: Guides/GuideToggle Animator (`Toggle.controller`, bool `Toggle`); uiTeamToggle: Teams/TeamToggle Animator (`TeamsToggle.controller`); synced bools isGuide = true, isTeams = true |
| PoolMenu (VRCBCE Menu (M.O.O.N)) | see below |

### PoolMenu values (M.O.O.N)

selectedColor (1,1,1), unselectedColor (0.5,0.5,0.5); useUnityUI true; player1..4UIButton:
`Main Menu/Players/Background Panel/Player1..4Button`; resetGameButton: `Reset Table Button`; lockMenu:
`Enable Table Button`; mainMenu: `Main Menu`; startGameButton: `…/Background Panel/Start`; leaveButton:
`…/Background Panel/Leave`; gameModeTxt: `Main Menu/Gamemode Category/GameModeReadout/GamemodeText`; guidelineStatus:
`Main Menu/Guides/GuideStatusText`; timer: `Main Menu/Timer/TimerText`; teamsTxt: `Main Menu/Teams/TeamStatus`;
player1..4MenuText: `…/PlayerNButton/PlayerNMenuText`; visibleTimerDuringGame: `In-Game UI Canvas/LookAtHead/Timer Text`;
timerCountdown: `In-Game UI Canvas/LookAtHead/Timer Circle` (filled Image); winnerText: `…/LookAtHead/Winnerinfo`;
tableUI: `In-Game UI Canvas/LookAtHead`; inGameScoreDisplay and scores[0..1]: `Score Canvas`; player1..4Score:
`Score Canvas/Player 1..4 Score Text`; teamAScore / teamBScore: `Score Canvas/Team A|B Score`; tableInfoScreen:
`Info Canvas`. Empty: gameModeButtons, guideLineButtons, teamsButtons, guideLineEnable/DisableButton,
timerButton/noTimerButton, player1..4Button. Strings: "American 8-Ball", "American 9-Ball", "Japanese 4-Ball",
"Korean 4-Ball", "Three Cushion Carom", "Guideline On" / "Guideline Off", noTimerText "No Limit", timerValueText
"{}s", timerOutputFormat "{}", "Teams: NO" / "Teams: YES", defaultEmptyPlayerSlotText "Open Slot", gameResetText
"The game was ended!", defaultEmptyplayerSlotTextWithUdonChips "{}uc to play".

These are the base menu prefab's values; the top-level prefab adds no overrides to them.

## Menu UI events

The M.O.O.N skin has **21 events**: 16 button `onClick` calls, 3 interact buttons and 2 player-trigger events.
(The "46" in the M2 brief matches the akalink menu's 46 `m_PersistentCalls` blocks, most of them empty
`m_OnCullStateChanged` lists; it does not describe this skin.)

| # | Object (under `VRCBCE Menu (M.O.O.N)/Main Menu/`) | Kind | Calls | Which does |
|---|---|---|---|---|
| 1 | Gamemode Category/GameModes/8Ball | onClick | PoolMenu `_Select8Ball` | manager `_Select8Ball` |
| 2 | …/GameModes/9Ball | onClick | PoolMenu `_Select9Ball` | manager `_Select9Ball` |
| 3 | …/GameModes/Korean | onClick | PoolMenu `_Select4BallKorean` | manager `_Select4BallKorean` |
| 4 | …/GameModes/Japanese | onClick | PoolMenu `_Select4BallJapanese` | manager `_Select4BallJapanese` |
| 5 | …/GameModes/3CC | onClick | PoolMenu `_SelectThreeCushionCarom` | manager `_SelectThreeCushionCarom` |
| 6 | Guides/GuideToggle | onClick | UIAnimationManager `_SwitchGuideMode` | toggles synced isGuide → PoolMenu `_EnableGuideline` / `_DisableGuideline` + Animator bool `Toggle` |
| 7 | Timer/TimerMinusButton | onClick | PoolMenu `_DecreaseTimer` | manager `_DecreaseTimer` |
| 8 | Timer/TimerPlusButton | onClick | PoolMenu `_IncreaseTimer` | manager `_IncreaseTimer` |
| 9 | Teams/TeamToggle | onClick | UIAnimationManager `_SwitchTeams` | toggles synced isTeams → PoolMenu `_DeselectTeams` / `_SelectTeams` + Animator bool `Toggle` |
| 10–13 | Players/Background Panel/Player1..4Button | onClick | PoolMenu `_SignUpAsPlayer1..4` | manager `_JoinGame(0..3)` |
| 14 | Players/Background Panel/Start | onClick | PoolMenu `_StartGame` | manager `_StartNewGame` |
| 15 | Players/Background Panel/Exit ("X") | onClick | PoolMenu `_LockTable` | manager `_LockTable` |
| 16 | Players/Background Panel/Leave | onClick | PoolMenu `_LeaveGame` | manager `_LeaveGame` |
| 17 | `VRCBCE Menu (M.O.O.N)/Enable Table Button` | Interact (ActivaterUdonEvent) | PoolMenu `_UnlockTable` | manager `_UnlockTable` (second, empty ActivaterUdonEvent on the same object) |
| 18 | `VRCBCE Menu (M.O.O.N)/Reset Table Button` | Interact (ActivaterUdonEvent) | PoolMenu `_EndGame` | manager `_ForceReset` |
| 19 | `UI Toggle` (root child) | Interact (InteractToggle) | toggles `VRCBCE Menu (M.O.O.N)` active | — |
| 20 | `LocalPlayerSensor` | player trigger enter | root `_LocalPlayerEnteredAreaNearTable` | — |
| 21 | `LocalPlayerSensor` | player trigger exit | root `_LocalPlayerLeftAreaNearTable` | — |

All UdonBehaviour calls were local `SendCustomEvent` (`networked` false); networking happens inside the manager.
PoolMenu's other public methods are called by PoolStateManager, not by UI: `_EnableResetButton`,
`_EnableUnlockTableButton`, `_EnableMainMenu`, `_UpdateMainMenuView(...)`, `_SetScore(isTeam2, score)`,
`_GameWasReset(reason)`, `_TeamWins(isTeam2)`, `_EnteredFlatscreenPlayerCamera(camera)`, `_LeftFlatscreenPlayerCamera`.

## Materials

| Material (same GUID as VRCBCE) | VRCBCE shader | URP | Runtime notes |
|---|---|---|---|
| Table-Main | Filamented Standard | URP Lit: albedo × 0.87, metallic map (R) + smoothness (A, × 0.8), emission map × (0.30, 0.71, 3.0) | `_EmissionColor` = team colour (rail light strip) |
| BallsCustom | VRCBCE/Surface Color Mask | URP Lit: `_BaseMap` Balls-BlueOrange, smoothness 0.9 | swap `_BaseMap` per mode (`sets`). Custom team colours (`_BallColour`/`_CustomColor`/`_Turnoff` with Balls-Custom-ColorMask/-Mask) not ported: the M.O.O.N table has `ballCustomColours` off; a Shader Graph would be needed if wanted (the two mask textures are in the package). |
| Cue, Cue2 | Filamented Standard | URP Lit: Cue-Diffuse, smoothness 0.8, emission map Cue-Emission × 0.01 | `_EmissionColor` = team colour |
| CueGrip, CueGripColor, CueHit, Marker | VRCBCE/Ghost Balls | `STBilliards/Ghost Rim` (`Art/Shaders/GhostRim.shader`, URP HLSL port, same fresnel maths, additive, instancing + single-pass-instanced stereo) | `_Color` (grips: active/inactive colour; marker: OK/not OK) |
| ContactShadow | Particles/Standard Unlit (Fade) | URP Unlit transparent (alpha) | |
| CueGuideline | missing in VRCBCE 1.6 (GUID `8b39b95a…` not in the repo) | URP Unlit transparent, (0.7, 0.7, 0.7, 0.6) | |
| 4-9BallUI | Particles/Standard Unlit (Additive) | URP Particles/Unlit, additive | used by `9ball_target` and the Plus/Minus particles |
| Calistoga SDF / Atlas Outline | TextMeshPro/Mobile/Distance Field | unchanged (TMP Essential Resources) | |

Ball meshes: `balls_all.fbx` (high quality) and `balls_opt.fbx` (low quality, PoolTableBallsSwitcher). The FBX
embedded materials are not used by the prefab.

## Assets left out

Other tables (CottonFox, Metal, Sci-Fi, Substance, Vintage, Classic) and their textures/shaders; akalink and esnya menus,
colour panels and `ColorPicker`/`PrefabColor`; Desktop UI and keyboard/Steam Deck prompt icons; `TTNorms-Black`
(commercial font) and its SDF; `Shaders/Filamented` (built-in pipeline, no licence) and the other built-in CG shaders;
`Matcap.png`, `Balls-Real.png`, `BallColorVisual.png`, fox ball textures; `spin.wav` and `phys_button_press.wav` are
in the package (VRCBCE Core Table Code / menus use them) although the M.O.O.N prefab does not reference them.

## Texture conversion

`Tools/import_upstream_assets.py` (repo root) copies the used assets with their `.meta` files (GUIDs kept) and
flattens the four PSD ball textures to PNG with Pillow (the PSD's stored composite; 1024² and 512²), keeping each PSD's
GUID. Nothing is above 2048 px, so nothing was downscaled.

## M3: the scripts

`Runtime/` holds three StageTime scripts (one class per file, global namespace, `StageTime.Billiards.asmdef`):

| Script | On | Ports |
|---|---|---|
| `BilliardsTable` | root | PoolStateManager and its partials (Base, Commands, EightBall, NineBall, Carom, ThreeCushionCarom), CueBallOffTableController, UIAnimationManager's two toggles |
| `BilliardsMenu` | `VRCBCE Menu (M.O.O.N)` | PoolMenu, LookAtHead (the in-game panel) |
| `BilliardsPlayerSensor` | `LocalPlayerSensor` | TriggerEventTriggerer (local player only) |

`Tools~/BilliardsPrefabWiring.cs` adds the scripts to the prefab and sets every reference and Inspector value in the
tables above; rerun it after changing the hierarchy:
`unity command script run --project-path <project> --file Packages/com.stagetime.billiards/Tools~/BilliardsPrefabWiring.cs --entry BilliardsPrefabWiring.Run`.

### Porting rules

- **Same maths.** Constants, formulas, the 12.5 ms step and the order of operations are VRCBCE's, including its
  quirks (see below). Only the storage changed: VRCBCE's synced working state is now plain fields, and the
  `[Synced]` snapshot (53 of 96 words) is written by `Serialize()`. See "M4: networking" for when it is written and
  applied. With `debugChecks` on, `Serialize()` logs an error if an object ball still moves (the snapshot carries
  only the cue ball's motion).
- **Table space.** Every position, velocity and spin is in the local space of `Core Table Code/Table Surface`;
  `Vector3.up` is the table's up. Several tables can stand at any position, rotation and scale. No statics, no
  singletons; constants are `const` / `static readonly`.
- **Enums → ints.** Game mode 0 = 8-ball, 1 = 9-ball, 2 = Korean, 3 = Japanese, 4 = three-cushion; reset reason
  0 = instance owner, 1 = player, 2 = invalid state, 3 = player left.
- **One-way calls.** StageTime stops two scripts that call back into each other, so the menu's buttons call the table
  directly and the table calls the menu to update the view. The 19 button events and 2 sensor events of the table
  in "Menu UI events" therefore target `BilliardsTable` (`_Select8Ball` … `_LeaveGame`, `_UnlockTable`, `_EndGame`,
  `_SwitchGuideMode`, `_SwitchTeams`, `_ToggleMenu`); the guards that lived in PoolMenu (`_SignUpAsPlayerN`,
  `_StartGame`, `_EndGame`) and UIAnimationManager now live in the table and read the menu's `isSignedUpToPlay` /
  `canStartGame`. The three interact buttons became uGUI Buttons on their world-space canvases.
- **Per-table materials.** VRCBCE changed the shared cue-grip materials; the port colours each table's own material
  instances, so tables don't change each other's grips.
- **Shadows** follow their balls in `LateUpdate` (PositionConstraint is not in the script API).
- **Simulation cap** `MAX_SIMULATION_TIME_PER_FRAME` is set in `Start` from `StageTimeInput.deviceClass`: Desktop
  0.1 s (VRCBCE's PC value, 8 steps a frame), everything else 0.05 s (its Quest value, 4 steps). A capped frame only
  slows the balls; the steps are the same on every client, so the results still agree.
- **Debug path.** `_DebugShoot` (also a context menu) hits the cue ball through VRCBCE's `HitBallWithCue` with
  `debugShotAngle` (table space, degrees from +X towards +Z), `debugShotElevation`, `debugShotSpeed` (cue speed, m/s)
  and `debugShotSpin` (strike offset / radius). `_DebugPlaceCueBall` drops the ball in hand at `debugCuePlacement`.

### VRCBCE behaviours kept on purpose

- Ball-in-hand on a new game also runs in carom modes (no marker shows), clamping the three-cushion cue ball to the
  head string, as VRCBCE does.
- `_TeamWins` says "Player 1 wins!" when player 2 has no name; `_IncreaseTimer` clamps to 60 after requesting the
  snapshot (the snapshot, written in `LateUpdate` as Udon serializes after the frame, carries the clamped value).
- Every client runs `Initialize8Ball` / `Initialize9Ball` on a new game, so each one jitters the rack by its own
  ±0.0001 m until the break's strike snapshot replaces it (measured 0.00015-0.00019 m apart).
- Ending a game on a foul leaves `isFoul` set, so the next menu change runs the turn-change path (marker logic) while
  the table is in the menus.

### Not ported yet

- Cues, desktop mode, the marker pickup and the bonk: done in M5 (below).
- SDK gaps (TODO(SDK) in the code): the table's realtime reflection probe (`ReflectionProbe`), cloth colour (the URP
  table material has no `_ClothColour`).

### Compiling with SDK 0.5 before it ships

The package needs SDK 0.5.0 (`LineRenderer`, `MeshFilter.sharedMesh`, `STParticles`, `STPhysics.RaycastAll`,
`StageTimeInput.deviceClass`). The committed manifest points at the released tgz, `SDK/com.stagetime.sdk-0.5.0.tgz`.
Until 0.5.0 ships, the simplest way is to reference the StageTime checkout's package directly:
`"com.stagetime.sdk": "file:<StageTime>/Packages/com.stagetime.sdk"`. From SDK WP5.2 the runner finds
`Tools/StageTimeScriptCompiler/stc` by walking up from the package and builds it (needs the .NET 8 SDK) into this
project's `Library/StageTimeSdk/stc`, leaving the checkout clean. EditorPrefs `StageTime.SDK.StcPath` or the
`STAGETIME_STC` environment variable can point at a specific stc.exe, stc.dll or stc source folder instead.

The older way, an unpacked 0.5 package with a published `stc` (needed with an SDK from before WP5.2):

1. Copy the StageTime repo's `Packages/com.stagetime.sdk` to `SDK/com.stagetime.sdk-0.5.0-dev` (git-ignored).
2. `dotnet publish <StageTime>/Tools/StageTimeScriptCompiler/stc/stc.csproj -c Release -r win-x64 --self-contained true
   -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o
   SDK/com.stagetime.sdk-0.5.0-dev/Tools~/stc/win-x64` (copy the source elsewhere first to keep the repo clean).
3. Set `"com.stagetime.sdk": "file:../SDK/com.stagetime.sdk-0.5.0-dev"` in `Packages/manifest.json` (UTF-8 without a
   BOM), and restore the tgz reference before committing. (The unpacked package's `package.json` may still say
   0.4.1; the manifest's path wins.)

To compile without Unity: `SDK/com.stagetime.sdk-0.5.0-dev/Tools~/stc/win-x64/stc.exe --world <out> --sdk
SDK/com.stagetime.sdk-0.5.0-dev/Runtime --api SDK/com.stagetime.sdk-0.5.0-dev/Runtime/Api/api.json --unity-managed
"<Unity>/Editor/Data/Managed/UnityEngine" Packages/com.stagetime.billiards/Runtime/*.cs`.

## M4: networking

### How the table syncs

- **Writing.** Where VRCBCE called `RequestSerialization()`, `RefreshNetworkData` takes ownership and sets
  `isSerializeRequested`; `LateUpdate` then copies the working state into the snapshot once. Udon serializes after
  the frame, so its snapshot carries what ran after the request: `OnRemoteGameOver` clearing the player ids, the
  `_IncreaseTimer` clamp, `OnNewGameStarted`'s rack and ball in hand, and the turn-change cue-ball reset with the
  collision fix-up of the steps left in that frame. One exception: `HandleCueBallHit` writes the strike snapshot at
  once, because the physics moves the object balls later in the same `Update` and the snapshot carries only the cue
  ball's motion.
- **Snapshot identity.** Every snapshot carries `syncSeq` (+1 per write) and `syncWriter` (the writer's player id).
  `OnDeserialization` skips a snapshot only when both match the last one this client wrote or applied. Two players
  acting within the ownership handover (StageTime's `SetOwner` keeps a non-owner's writes in a pending overlay for up
  to 2 s, last writer wins) both write seq N+1; the loser now applies the winner's snapshot instead of ignoring it.
  While this client's own writes are pending, reads return them, so its own snapshot matches and nothing is applied.
- **Applying.** A foreign snapshot cancels a requested write and clears `isSimulatedByUs` (a reset that stops our
  shot must not make us run the rules for the next one). As in VRCBCE, a snapshot that arrives while a turn runs is
  held until the balls settle.
- **Late join.** `Start` writes the initial snapshot only for the first owner (`syncSeq == 0`); a late joiner keeps
  `lastAppliedSeq` at 0, so StageTime's join-time `OnDeserialization` (after `Start`) applies the table. The first
  snapshot a client applies is a catch-up: `OnNewGameStarted` sets up the mode's visuals (textures, ball colours,
  active balls, meshes, pocket blockers) but keeps the snapshot's balls, pocketed state and scores, and shows the
  marker only when the snapshot has ball in hand. A catch-up during a running shot is read at once and the shot is
  simulated from the strike snapshot. A catch-up in the menus (`OnCatchUpInMenus`) lays out the last game's table
  from the snapshot (mode visuals, balls, pocketed balls on the rail, the winner's colour) and shows how it ended;
  VRCBCE ran it as a game over or a turn change, which left the starting rack and cleared the synced players locally.
  The menu is pushed again on the first `Update` after the catch-up (`PushMenuState`): TODO(SDK) calls into a sibling
  script from the join-time `OnDeserialization` are dropped while that script hasn't loaded.
- **Game over before turn change.** VRCBCE's `ReadNetworkData` checks new game, then turn change, then game over. A
  reset sets `isTeam2Turn` to false, so a reset on team 2's turn ran as a turn change: the players stayed and no
  reason showed. The game over is now checked before the turn change.
- **Local slot.** `localPlayerID` is derived from the synced player ids in every `ReadNetworkData` (VRCBCE set it in
  `_JoinGame` and kept it), so a sign-up lost to another writer can't leave a stale slot.
- **Players leaving.** VRChat hands a leaver's objects to the master before `OnPlayerLeft`. In StageTime the master
  reclaims a script object whose owner left a moment later, so `OnPlayerLeft` acts on the owner or, when the owner is
  gone (unknown, the leaver, or invalid), on the master. `OnOwnershipTransferred` to the local player also clears any
  slot whose player is gone (for a master that learned it was master after `OnPlayerLeft`). As in VRCBCE: in the
  menus the leaver's slot is cleared, in a game the table resets (reason 3). `RemovePlayerFromGame` now matches the
  player id against the four slots (VRCBCE switched on 0-3, so it never removed anyone).
- **Timer.** When the shot clock runs out, the owner of the shooting team's grip fouls the turn (VRCBCE); with no
  owner known (nobody has held the cue yet), the master does, so a
  timed-out turn always ends.
- **VR cue speed.** `AimAndHitCueBall` divides the tip's travel since last frame by `Time.deltaTime`. VRCBCE divides
  by `Time.fixedDeltaTime`, which VRChat ties to the headset's refresh rate; StageTime's is a fixed 0.02 s, which would
  make VR shots 1.4-2.4x too weak at 72-120 Hz.

### SDK 0.5 APIs now used

- Guideline: `UpdateGuidelineLength` is ShotGuideController: `STPhysics.RaycastAll` along the guideline's +X up to
  2 m; the nearest hit on a ball or under `Table Mesh` ends the line (VRCBCE masked the ray to the table's layer; the
  prefab is all on Default now and a single `Raycast` would stop at players), and `LineRenderer.endWidth` narrows with
  distance. Screenshots: line to the far rail and line stopping at the rack's apex ball.
- Carom cue-ball meshes: `MeshFilter.sharedMesh` swaps `cueballMeshes` (balls_all `Ball_00`, `Ball_00_1`) on balls 0
  and 9 per turn; 8-ball and 9-ball put `Ball_00` and `nineBall` (`Ball_9`) back.
- +1 / -1: `STParticles.Emit` at the ball, with the Plus/Minus systems' start values (speed 0.1 m/s up the cone's
  axis, size 1, lifetime 5 s, white). The systems no longer move.
- Not used: `Renderer.sharedMaterials` (the table mesh has one material). `ReflectionProbe` is still missing.

### Harness (one Editor, tables as clients)

`Tools~/BilliardsSyncHarness.cs` plays the network between the demo's two tables and three spawned late joiners:
it copies a table's `[Synced]` fields into another and calls its `OnDeserialization`, gives each table its own player
id, and drives physics synchronously. Open `Assets/Scenes/BilliardsDemo.unity`, enter Play Mode, run `Spawn`, then
`Run` (see the file header). 241 checks (61 in M4, 48 in M5, its review and M9, 132 rules checks in M6, also run alone with `Rules`; see "M6: Rules checklist"): the 8-ball regression (break, scratch → foul and ball in hand anywhere, early
8 → loss, win, reset) and the networking above (menu changes both ways and the timer clamp, a repeated snapshot,
simultaneous sign-up with equal seq, start and break with a watcher and a mid-shot late joiner simulating to
bit-identical object balls in the same number of steps, late join at rest without a fresh rack, timer expiry for the
grip owner and a watcher, a reset arriving during our own shot, the owner leaving mid-shot, a leaver in the menus,
late join after game over). What it can't show: real ownership (the preview's single player owns everything), the
pending overlay and its 2 s timeout, `IsMaster` and `GetOwner` on real clients, and timing.

### Two-client test checklist (StageTime app + a second client)

Clients A and B, plus C joining late. Use one table; repeat one item on the second table to check the tables stay
independent. "Same" means the same balls in the same places (compare screenshots or the pocketed rack), the same
scores, turn colour and menu.

1. **Menu changes both ways.** A unlocks; B sees the menu. B picks 9-ball, A sees it; A raises the timer to 60 (one
   more press stays 60), B sees 60; B toggles teams and guideline, A sees both; A locks with X, B sees the lock button.
2. **Simultaneous sign-up.** Both press a player slot within about a second (A Player 1, B Player 2). Within 2 s
   both show the same slots (one sign-up may be lost; that player sees their slot open and can press again; nobody is
   shown in a slot the other client doesn't show). Repeat with both pressing the same slot: one name on both.
3. **Start and break.** A starts (8-ball). B sees the rack and A's ball in hand behind the head string; A breaks.
   Same result on both after the balls stop; turn colour and score the same.
4. **Late join at rest, mid-game.** After a few turns, C joins. C sees the current balls (not a fresh rack), the
   right ball set and pocketed balls on the rail, scores, turn colour, and the marker only if someone has ball in hand.
5. **Late join mid-shot.** A takes a long shot; C joins while the balls roll. C's balls end where A's and B's do.
6. **Scratch and ball in hand.** A pockets the cue ball. B gets ball in hand anywhere on all clients (marker shows),
   places it, and plays on.
7. **Timer expiry.** Set 10 s, start, let the shot clock run out without shooting (nobody holds a cue). The turn
   changes once, as a foul, on all clients (the master fouls it); nobody is stuck unable to play.
8. **Owner leaves mid-shot.** A (the shooter, so the owner) shoots and quits while the balls roll. B and C: the
   table resets ("A player left, so the table was reset."), player slots empty. Then B and C can sign up and start.
9. **Player leaves in the menus.** A and B signed up; B leaves. A and C see B's slot open within a second or two.
10. **Owner leaves in the menus.** The last writer (owner) leaves while signed up; the others see the slot open.
11. **Game over, then late join.** Finish a game (or early 8). C joins afterwards: C sees the menu, empty slots,
    and can sign up; the last game's balls don't come back as a fresh rack.
12. **Reset.** A spectator who is neither master nor instance owner presses Reset during a game: nothing (VRCBCE's
    rule); a player, the master or the instance owner: reset on all clients with the reason text.
13. **Carom.** Korean 4-ball: the white and yellow cue balls swap meshes each turn on all clients; +1 / -1 particles
    appear at the hit ball on all clients.
14. **Quest and PC together.** One client on Quest: shots agree with the PC client (the simulation cap differs:
    0.05 vs 0.1 s per frame).

## M5: cues and input

### Scripts

| Script (object) | VRCBCE | Role |
|---|---|---|
| `BilliardsCue` (Team n Main Grip, `STPickup`) | PoolCue | Moves the cue (Team n Cue Parent) from the grips' synced poses; access, respawn, arming |
| `BilliardsCueOffhand` (Team n Offhand Grip, `STPickup`) | PoolOtherHand | The second grip; its trigger locks the aim point (synced) |
| `BilliardsMarker` (marker, `STPickup`) | PoolPositioner | Ball in hand: dropping it places the cue ball |
| `BilliardsCueBall` (Table Surface/Cue Ball) | CueBallOffTableController | The bonk (`OnPlayerCollisionEnter`, cue ball faster than 0.1 m/s) |
| `BilliardsDesktopView` (Core Table Code/Desktop Camera, `STCamera`) | PoolStateManager's desktop mode, Desktop UI | Desktop and phone aiming, HUD, ball in hand placement |

The table never calls the cues, the marker or the view (written before SDK 0.5 allowed re-entrant calls; the reads
below are cheap, so they stay): they call the table (`_StartHit`, `_EndHit`, `_PlaceBall`, `_LocalPlayerPickedUpCue`, `_SetDesktopView`, `_DesktopShoot`,
`_DesktopMoveCueBall`, `_DesktopPlaceCueBall`) and poll its read-only properties every frame (`IsCueAccessAllowed`,
`CueRespawnSerial`, `TableIsActive`, `CanEnterDesktopView`, `IsDesktopLocalTurn`, `DesktopTurnSerial`, `TurnCueIndex`,
`CueBallPosition`, `IsLocalBallInHand`, `IsCueBallBlocked`). VRCBCE's `_AllowAccess`, `_DenyAccess`, `_Respawn` and
`_EnableTable` calls from the table became these properties. The view calls the menu (`_EnteredFlatscreenPlayerCamera`).
Everything is per table: two tables have two views, two cameras and four cues.

`Tools~/BilliardsPrefabWiring.cs` adds the pickups and scripts and rebuilds Desktop Camera and its HUD on every run.

### Access (all platforms)

As in VRCBCE, access lasts the whole game, not one turn: team 1's players may hold team 1's cue, team 2's players
team 2's, a practice player both; spectators none. Shooting checks the turn (`_StartHit`, `_DesktopShoot`). When the
game ends the table bumps `CueRespawnSerial`: every client drops its cue and the grips' owner respawns them. The
respawn stays pending until it is sent: when the owner has left, the master takes the grips and respawns them once
the ownership arrives. Theft is
allowed (VRCBCE). Holding a grip takes its ownership (StageTime), and the shooter takes the table's ownership when
they strike (M4), so the shot clock's "owner of the shooting team's grip" is now a real owner.

### VR

- Pick up the main grip (the butt): the other-hand grip appears 0.55 m along the cue and becomes pickupable. Take it
  with the other hand. The cue sits on the main grip and points at the other grip, so it moves with both hands.
- Main-hand trigger: arms the shot. The cue then slides only along the line it had when armed, by how far the main
  grip moves along that line; the table sweeps the tip through the cue ball (VRCBCE `AimAndHitCueBall`). Strike speed
  = the tip's travel since last frame / the time of the frame that moved it (`cueTipTravelTime`, the previous
  frame's `Time.deltaTime`: the cue moves the tip in `LateUpdate`), capped at 20 m/s; see M4 for why not
  `fixedDeltaTime`. Release disarms. Only the player whose turn it is strikes (anyone in practice).
- Other-hand trigger: locks the point the cue aims through (a bridge) until released or dropped. The lock counts
  only while the grip is held, and is cleared when someone takes the main grip or the master reclaims the grip.
- On a hit: a pulse on the hand holding the turn's main grip (`STPickup.currentHand` of `cuePickups[TurnCueIndex]`;
  amplitude `hitHapticAmplitude`, 0.6, scaled by the shot; not in VRCBCE).
- The use prompt on the main grip reads "Arm shot".
- Others see the cue: it is computed on every client from the grips' synced poses and the synced lock point.

### Desktop and phones

Picking up a cue near the table (inside LocalPlayerSensor) lets the player open the table's view: the table's
`STCamera` (VRCBCE desktop_camera: 2.1 m over the table, 60 degrees, near 0.01, cut in and out) with movement and
look locked (the camera's `lockMovement` and `lockLook` also cover VRCBCE's `Immobilize` and look capture, so the
view doesn't set those itself). On the player's turn the camera looks
down the cue from its butt, as in VRCBCE; otherwise it looks down on the table. The grips are hidden while a desktop
player holds them, and remote players see the cue upright at the holder (VRCBCE). The HUD is a top-level Screen Space
canvas under the camera (StageTime's HUD rule: drawn on desktop and phones, hidden in VR and while StageTime's menus,
keyboard or loading screen are up; the runtime owns `canvas.enabled`, so the view shows and hides it with `SetActive`).
It scales with the screen (1280 x 720 reference, match 0.5) and its content sits under `Safe Area`, which the view
stretches to `StageTimeScreen.safeAreaMin`/`safeAreaMax` when it opens and on `OnScreenChanged`. Everything is
anchored to an edge: the status and the controls for the current input method at the top (auto-sized), CUE TILT (0 to
89 degrees) on the left, the SPIN circle with its dot and SHOT POWER (VRCBCE's power bar, 0 to 0.5 force) on the right.
The middle and the bottom corners stay clear for the table and a phone's on-screen controls.

| Action | Keyboard and mouse | Gamepad | Touch (on-screen controls) |
|---|---|---|---|
| Pick up a cue | Left mouse on a grip | Grab (left shoulder) | Tap the grip |
| Open the view | Left mouse (Use) or F | Right trigger or left trigger | Action button |
| Aim (turn round the cue ball) | Mouse left/right, Left/Right arrows (15 degrees/s) | Right stick | Swipe |
| Tilt the cue | Mouse up/down, Up/Down arrows (15 degrees/s) | Right stick | Swipe |
| Spin (strike point) | W A S D | Left stick | Move stick |
| Shoot | Hold left mouse, release | Hold right trigger, release | Hold the action button, release |
| Ball in hand: move the cue ball | W A S D or mouse | Either stick | Move stick or swipe |
| Ball in hand: place it | Left mouse | Right trigger | Action button |
| Leave the view | Space or F | Y or left trigger | Jump button |
| Drop the cue (leaves too) | Right mouse | B | Drop button |

The maths is VRCBCE's `HandleUpdatingDesktopViewUI`: the aim point turns round the cue ball by the look input;
`desktopAngle` starts at 10 and is clamped to 0..89; the strike point moves by the move input per second and is
clamped to radius 0.9; holding Use adds 0.15 force per second up to 0.5 and pulls the cue back by it; release shoots
along the cue's tip with speed `Mathf.Pow(force * 2, 1.4) * 7` m/s (`_DesktopShoot` → `HitBallWithCue`, so spin,
squirt and jumps behave as for VR). The cue's pose is `rotation = yaw(aim) * AngleAxis(angle, right)`,
`position = tableSurface.TransformPoint(ball + rotation * (hit.x * BALL_PL_X, hit.z * BALL_PL_X, -0.89 - force))`.
The first frame after opening is skipped (VRCBCE).

The view closes when the player leaves it, drops the cue, walks out of the table area, the game ends and the table
goes back to its menus (`TableIsActive`), another camera takes over or the player enters VR (`OnCameraDeactivated`),
the camera isn't shown a frame after `Activate`, or the script is disabled. On closing it restores the camera and the
menu's look-at.

A release shoots, as in VRCBCE (a mouse quick click too), except a touch tap (held under 150 ms, 0.0225 force; VRCBCE's quick-click shot at about 0.0004 force),
which is ignored so a tap on the action button doesn't shoot. When StageTime's menu or a text field takes the input
(`OnInputBlockedChanged(true)`), a charging shot is cancelled and the aim put back; the release StageTime then sends
arrives with `StageTimeInput.isBlocked` true and is ignored, so opening the menu never shoots.

### Ball in hand

VR: the marker is a pickup for the player with ball in hand; the cue ball follows it while held (clamped to the
table, and to the kitchen on the break) and dropping it places the ball. Desktop and phones: the same marker works,
and the view also places the ball (from above; move it, then Use). A ball that touches another can't be placed, and
the status line says so. While nobody holds the marker the ball leads it (it is never written while held).
The player with ball in hand takes the marker's ownership when it starts; other clients' cue balls follow the synced
marker without writing it, clamped like the owner's (the kitchen limit, `BallInHandMaxX`, comes from synced state).
A held marker is read in world space (the hand unparents it). Dropping it calls `_PlaceBall` only when the player let go (`STPickup.lastDropReason == Player`; the
table hiding or disabling the marker, a theft or a respawn don't), and `_PlaceBall` still acts only while
the ball in hand is the local player's (`isRepositioningCueBall`, not in the menus, the local turn, the marker still
pickupable), so a drop the table forces (the ball in hand passing on) changes nothing.
A selection the player's side cancels (desktop: opening the StageTime menu; VR: hand tracking lost) also drops with
`Disabled` and doesn't place the ball: nothing hides the marker or ends the ball in hand, so it goes back onto the
ball, stays pickupable, and the player grabs it again (or places from the desktop view). Kept on purpose: a menu
opening mid-move isn't a decision to place (harness: "an interactor-side cancel").

### Changes from VRCBCE, and why

- **HUD on the screen, laid out for it.** VRCBCE used a fixed Screen Space Overlay canvas. Here the canvas scales
  with the screen and is anchored inside the safe area, so a portrait phone keeps everything on screen (M9; until M9
  it was a world-space square in front of the camera whose sides fell off a portrait screen).
- **Esc → Jump; E → F (SecondaryUse).** Esc opens StageTime's own menu and E is not a StageTime input. Use still opens
  the view, as VRCBCE's `InputUse` did, but only after the click that picked the cue up is released (Use and Grab
  share the left mouse button).
- **Look input in degrees.** `StageTimeInput.lookDelta` is degrees from the mouse, the right stick and the phone look
  pad alike, so all three aim. The arrow keys are read only on a keyboard (on a gamepad `look` is the right stick,
  already in `lookDelta`). VRCBCE turned 0.25 degrees per frame on the arrows; this is 15 degrees per second, the same
  at 60 fps.
- **Ball in hand in the view** (new): VRCBCE desktop players had to grab the marker with the mouse. The marker still
  works. The press that places the ball must be released before Use charges a shot (otherwise releasing it shot).
- **Prompts.** VRCBCE's screen prompt ("Start playing: E") is the pickup's use text ("Aim shot"); inside the view
  the HUD shows the controls for `StageTimeInput.method` and switches on `OnInputDeviceChanged` (`inputMethod` /
  `OnInputMethodChanged` until the SDK merged main's input devices, 2026-11-28).
- **Other-hand lock.** VRCBCE moved the held other-hand grip back to the lock point every frame and reparented it.
  A held StageTime pickup can't be moved by script (and is unparented by the hand), so the lock is a synced point.
- **Haptics** (new; VRCBCE had none): a pulse on the strike, scaled by the shot, on the hand holding the cue.
- **Not changed:** the view stays open across turns with the overhead camera (VRCBCE), every release shoots, a touch tap aside (VRCBCE's
  `isDesktopSafeRemove` is always false after charging), and the camera sits at the cue's butt.

### Known behaviour from the two-client test (not changed)

- **Late join mid-shot.** The joiner simulates the shot from the strike snapshot, so it runs behind the others by
  the time it took to join. When the shooter's settled snapshot arrives, `OnDeserialization` copies it into the
  working state before checking `turnIsRunning` (that snapshot's value, false), so the joiner's simulation is cut
  short and its balls jump to the final positions (exact). VRCBCE does the same: Udon writes the synced fields
  before `OnDeserialization`, and only a snapshot with a running turn is held. Holding a settled snapshot until the
  local simulation settles would remove the jump; not done here, to keep VRCBCE's behaviour.
- **Ghost Rim on an Android Editor clone.** The Android world bundle and its shader bundle include
  `STBilliards/Ghost Rim` (`upload.json` lists it, built from the package). An Editor loads another platform's bundle
  as foreign (`STWorldLoader`: native = the Editor's host platform) and swaps shaders by name; the app has no
  shader of that name, so it falls back to URP Lit. On an Android device the bundle is native and the shader is used.

### Tests (Play Mode, one Editor)

- `stc`: 0 errors. Sizes after the review: BilliardsTable 46,796 B (53 of 96 synced words, unchanged),
  BilliardsDesktopView 7,087 B, BilliardsMenu 6,023 B, BilliardsCue 4,643 B, BilliardsCueOffhand 1,132 B (4 synced
  words), BilliardsCueBall 453 B, BilliardsPlayerSensor 372 B, BilliardsMarker 210 B.
- VR stroke maths: the grips driven along scripted strokes (2, 4, 1.2 and 6 m/s; centre, 1 cm and -1.2 cm side
  offsets; yaws 0, 35, -120, 70; pitch 0 to 12 degrees down; a 0.2 m/s vertical hand wobble; a frame hitch, a
zero travel time and the 20 m/s cap), the table's tip sweep run
  per frame. The armed cue keeps its line (0.0000 degrees), the strike speed is the tip's travel / frame time, and the
  cue ball's velocity and spin equal VRCBCE's `HitBallWithCue` written with its `Plane` (within 1e-3). Centre hit:
  2 m/s → 3.008 m/s = 2v / (1 + m/M), along the stroke. Side hits squirt 3.9 and 4.6 degrees; the 12 degree stroke
  jumps (v.y 0.64).
- Desktop flow on the demo's two tables (input driven through the view's debug fields and the input events, the
  physical mouse and keyboard disabled): enter with ball in hand, move the ball (clamped to the kitchen), place it,
  aim (the cue's pose equals the formula above to 1e-5 m, the camera sits on it), tilt to 52 degrees, spin clamped to
  0.9, charge (bar = 2 x force), release at 0.42 → 5.41 m/s shot, camera back overhead, then leave by Jump,
  SecondaryUse, dropping the cue, leaving the area, disabling, and the game ending; table B's view opens while A's is
  closed and moves only B's cue.
- `BilliardsSyncHarness`: 108 checks, now including cue access per team, ball in hand only for the breaker, none for
  a late-joining spectator and none after the game, and the review's: a watcher's ball following the synced marker
  and clamped to the kitchen, a forced marker drop (B2) on a client without ball in hand and while the ball in hand
  passes on, a held marker on a moved and rotated table (B1), the other-hand lock without a holder (H1), a respawn
  whose grip owner left (H2, the master takes the grips), a reset on team 2's turn, and a late join after a game
  (the last game's balls, the result, the menu pushed again on the first Update).
- Review checks (scratchpad scripts): strikes only on the local turn, `CueState` bits, the resting cue not rewritten
  in the menus, VR re-read on `OnInputMethodChanged` (now `OnInputDeviceChanged`), the view leaving when the camera is lost or not shown after
  `Activate`, a touch tap not shooting while a touch hold and a mouse quick click do.
- Screenshots: desktop aim (HUD, guideline) and a two-handed VR cue pose.

Not tested: real pickups (the local preview has none, so tests call `OnPickup`/`OnDrop`), VR in a headset, a phone's
on-screen controls (the preview's input method is always keyboard and mouse), and two real clients.

### SDK gaps (TODO(SDK), no workarounds)

Resolved by SDK 0.5 in M9: `STPickup.currentHand` (hit haptics), the input-blocked signal (menu release), the HUD
layout (`StageTimeScreen` safe area, `RectTransform` anchors), `STPickup.lastDropReason` (marker drop) and
re-entrant calls (the marker calls `_PlaceBall` directly). Interact on trigger colliders isn't needed (the grips and
the marker are pickups). Still open:

- `ReflectionProbe` (the table's realtime probe) and the cloth colour: see "Not ported yet".
- Unity constraints in worlds (WP5): the cue follows its grips by script, as in VRCBCE.
- Sibling scripts at join: calls from the join-time `OnDeserialization` into a script that hasn't loaded are dropped;
  the table pushes the menu state again on its first `Update`.
- Local preview: no pickups (tests call `OnPickup`/`OnDrop` or set a fake `STPickup.Backend`), and it reads the
  physical mouse even when the Game view isn't focused. Its input method can now be switched (STLocalPreview's
  Input Method).

### M9 tests (SDK 0.5 APIs)

- `stc`: 0 errors. BilliardsTable 47,227 B, BilliardsDesktopView 7,776 B, BilliardsCue 4,715 B, BilliardsMarker 270 B.
- `BilliardsSyncHarness`: 241 checks, 0 failures (new: a forced drop of the local player's own marker doesn't place
  the ball, a Player drop does; the B2 forced drop reports Disabled).
- Desktop flow (the M5 steps): 0 failures, plus the menu opening while charging (a runtime proxy reports
  `isBlocked`): the charge is cancelled, the release doesn't shoot, the view stays open and the next charge shoots.
  With SDK 0.5's deferred built-in events, a table's view closes the frame after another table's camera takes over.
- Haptics: with the turn's grip held in the left hand only the left pulses, in the right hand only the right, and
  nothing when the grip isn't held.
- Local preview: the HUD at 1920 x 1080 with keyboard and gamepad prompts, and at 1080 x 2340 (portrait phone) with
  touch prompts, everything on screen.

### Two-client checklist additions

14. **Cue access.** A (team 1) and B (team 2) start a game: A can take only the blue cue, B only the orange one; C
    (spectator) neither. In practice A can take both. After the game both cues go back to the table for everyone.
15. **VR stroke.** A in VR holds both grips; B sees the cue between A's hands. A arms and strokes: the ball goes
    where the cue points, at a speed matching the stroke, on both clients; A feels the hit in the cue hand only.
16. **Bridge.** A presses the other-hand trigger and moves the hand: the cue keeps aiming through the locked point,
    on B too.
17. **Desktop and phone.** B on desktop takes the cue near the table, clicks to open the view, aims, sets spin,
    shoots with a held click. A sees B's cue upright, then the shot. B opens the StageTime menu (Esc) while charging:
    no shot. Repeat on a phone with the on-screen controls,
    and check the prompts change between touch and a connected gamepad.
18. **Ball in hand.** After a scratch, the VR player moves the marker and drops it; the desktop player places with
    the view. Both clients agree on the spot; a ball touching another can't be placed.
19. **Exits.** In the view: drop the cue, walk away, end the game (Reset): each closes the view and gives the
    camera back.
20. **Bonk.** Knock the cue ball off the table into a player: the bonk plays.

## M6: Rules checklist

The rules are VRCBCE 1.6.0b3's, read from `Upstream~` (`PoolStateManager.Base.cs`, `.EightBall.cs`, `.NineBall.cs`,
`.Carom.cs`, `.ThreeCushionCarom.cs`, `.Commands.cs`, `PoolMenu.cs`), not from real-world billiards rules. Where VRCBCE
differs from the real game, the port does what VRCBCE does; those rules are marked *VRCBCE*.

### How it is checked

- **Code diff.** The rules functions of upstream and `BilliardsTable.cs` were compared statement by statement after
  normalising (comments, logging, braces, `Convert.ToInt32(b)` → `b ? 1 : 0`, enum → int). 17 of 41 rules functions
  are identical; the rest differ only as listed under "Differences from VRCBCE". No rules logic differs.
- **Oracle.** `BilliardsSyncHarness` holds VRCBCE's rules transcribed verbatim (class `Vrcbce`: `HandleEndOfTurn`,
  the per-mode end-of-turn and scoring functions, `IsFirstEightBallHitFoul`, `GetLowestNumberedBall`,
  `IsCueContacting`, `OnTurnOverGameWon` / `OnTurnOverFoul`), with only the logger, sounds, effects, colours and
  networking taken out. Every check below runs the table's rules and the oracle on the same state and compares the
  result (game over, winner, foul, turn, turn id, open table, groups, break flag, scores, carom cue ball spots).
  - 8,000 random end-of-turn states (8-ball 3,000, 9-ball 2,000, each carom mode 1,000): all agree.
  - 16,136 carom collision sequences through `HandleBallCollision` (every sequence of up to 5 hits on the Korean and
    Japanese balls, and up to 4 on the three-cushion balls with every cushion count, from 0, 9 and 10 points, both
    teams, break and not): all agree.
- **Shots in Play Mode.** Each rule below is a deterministic shot on the demo's table A in practice mode: ball
  positions and pocketed state set directly, the cue ball struck with `_DebugShoot` (or its velocity set directly,
  for leaving the table), the shot simulated step by step, then the rules run. Carom shots that must reach a second
  ball are found by running the shot without that ball and placing it on the cue ball's path, clear of every ball's
  path.

Run: Play Mode in `Assets/Scenes/BilliardsDemo.unity`, then `BilliardsSyncHarness.Spawn` and `BilliardsSyncHarness.Run`
(all 240 checks) or only `BilliardsSyncHarness.Rules` (132). Result at M6: **240 checks, 0 failures**.

### 8-ball

| Rule | Result |
|---|---|
| Break: ball in hand behind the head string (x ≤ -0.5334, the head spot's line); a placement past it is clamped | pass |
| Open table at the start | pass |
| 8 pocketed on the break: the breaker loses (*VRCBCE*: no re-rack or spot) | pass |
| No legal-break rule (four rails or a pocketed ball), no "rail after contact" foul (*VRCBCE*: not implemented; its 9-ball code has a TODO) | n/a |
| Open table, the shooter pockets a ball: groups assigned to the group with more balls down, shooter continues (*VRCBCE*: also on the break) | pass (blue for team 1; orange for team 2) |
| Open table, equal numbers of each group down: stays open, shooter continues | pass |
| Open table, first contact the 8: foul | pass |
| No ball hit: foul | pass |
| Scratch (cue ball pocketed): foul; cue ball back at the table's centre | pass |
| Cue ball off the table: foul; the turn ends 3 s later (the bonk) | pass |
| Wrong group hit first: foul | pass |
| Own ball pocketed (no opponent ball): shooter continues | pass |
| An opponent ball pocketed (with or without own): turn passes, no foul | pass |
| Legal hit, nothing pocketed: turn passes, no foul, no ball in hand | pass |
| Group cleared, the 8 hit first but not pocketed: foul (*VRCBCE* treats the 8 as a wrong ball until it drops) | pass |
| Group cleared, 8 pocketed legally: win | pass |
| Group cleared, 8 pocketed with a scratch (follow shot): opponent wins | pass |
| Group cleared, wrong ball first knocks the 8 in: opponent wins | pass |
| 8 pocketed before the group is cleared: loss | pass |
| Foul: the next player has ball in hand anywhere (x up to the far rail); the cue ball can't be placed touching a ball | pass |
| Scores: team A / B show the balls of their group down (the 8 counts for the winner after the game) | pass |

### 9-ball

| Rule | Result |
|---|---|
| Rack: balls 1-9 in a diamond, the 1 on the foot spot, the 9 in the middle; 10-15 off the table; 9-ball ball set; target marker on | pass |
| Break: ball in hand behind the head string | pass |
| Lowest ball first and any ball pocketed: shooter continues; the target marker and cue colour move to the new lowest ball | pass |
| Combination (lowest first, another ball in): continues | pass |
| Lowest first knocks the 9 in: win (any time, including the break) | pass |
| Not the lowest ball first: foul, ball in hand anywhere | pass |
| Not the lowest ball first and the 9 goes in: opponent wins (*VRCBCE*: no respot of the 9) | pass |
| No ball hit, scratch, cue ball off the table: foul | pass (scratch shot; the others in the fuzz) |
| Legal hit, nothing pocketed: turn passes, no foul | pass |
| Lowest-ball order 1-7, then 8 (index 1), then 9 | pass |
| No push-out, no three-foul rule, no rail-contact rule (*VRCBCE*: not implemented) | n/a |
| No scores shown | pass |

### Japanese 4-ball (carom)

| Rule | Result |
|---|---|
| Rack: cue balls on ±0.8001 (white = index 0, the shooter's; yellow = index 9), reds on ±0.5334; pocket blockers on; 4-ball set; scores 0 | pass |
| The cue ball hits two different balls: +1; a third different ball: +1 more (the other cue ball counts as a ball) | pass (shot: +1; sequences: all) |
| Same ball twice: no extra point | pass (sequences) |
| A point: shooter continues; no point: turn passes and the two cue balls swap places (the next shooter's ball is index 0) | pass |
| Score capped at 10; reaching `scoreNeededToWinCarom` (10) wins | pass |
| Cue ball off the table: back on the shooter's spot; if blocked the other spot; if both blocked the centre and a foul flag that gives the next player ball in hand (*VRCBCE*) | pass |

### Korean 4-ball (carom)

| Rule | Result |
|---|---|
| Rack as Japanese | pass |
| Both reds: +1, shooter continues | pass |
| Touching the opponent's cue ball (index 9): -1 once per shot (not below 0), turn passes even after a point | pass (3 → 2; 0 stays 0) |
| One red only: no point, turn passes | pass (fuzz, sequences) |
| Win at 10 | pass |
| Cue ball off the table: as Japanese | pass (fuzz) |

### Three-cushion carom

| Rule | Result |
|---|---|
| Rack: white (index 0) at (+0.5334, 0.1825), yellow (index 2) on the foot spot, red (index 9) on the head spot (*VRCBCE*: "for some reason yellow and red are swapped") | pass |
| The opening ball in hand clamps the white behind the head string (*VRCBCE*: carom modes use the break's ball in hand without a marker) | pass |
| Both object balls with three or more cushions before the second: +1, continues | pass (3 cushions) |
| Second ball before the third cushion: no point, turn passes | pass (2 cushions) |
| One point per shot at most | pass (sequences) |
| On the break the yellow (index 2) must be hit first | pass (red first: no point; yellow first: +1) |
| Win at 10 | pass |
| Cue ball off the table: head spot, else the centre, else the foot spot; no foul | pass |

### Turns, players and options

| Rule | Result |
|---|---|
| Turn passes: turn id +1, the other team's cue colour and table light; a continued turn keeps the turn id | pass |
| Practice (one player signed up in slot 1): both cues, every turn is theirs | pass |
| Teams: players 1 and 3 are team 1, 2 and 4 team 2; any team member may shoot on the team's turn (*VRCBCE*: no rotation within a team) | pass |
| Shot clock runs out: foul, turn passes, ball in hand anywhere (the grip owner, or the master, fouls it: M4) | pass |
| Menu: modes read "American 8-Ball", "American 9-Ball", "Korean 4-Ball", "Japanese 4-Ball", "Three Cushion Carom" | pass |
| Menu: timer "No Limit" at 0, steps of 5 s, 0 to 60 | pass |
| Menu: past 60 the presser's menu reads "65s" until the next refresh while the snapshot has 60 (*VRCBCE* clamps after the refresh) | pass |
| Menu: guideline and teams toggles | pass |
| Win and reset texts; who may reset (M4) | pass |
| Undo / redo in practice | n/a: VRCBCE 1.6 has none |

### Differences from VRCBCE

None in the rules. The code diff shows only these, all intended:

- Ownership through `TakeOwnership` (VRCBCE `Networking.SetOwner`); the snapshot is written in `LateUpdate` and at
  strike time (M4).
- Removed: the logger and OSC slogger, `PoolCue.tableIsActive` (the cues read `TableIsActive`), the custom ball
  colour slider (M.O.O.N has none), `RenderProbe` (SDK gap).
- Game over is checked before a turn change, the local slot is derived from the synced ids, late joiners catch up
  without a fresh rack, and the shot clock falls back to the master (M4).
- Ball in hand: the kitchen limit is derived from synced state (`BallInHandMaxX`, same values as VRCBCE's
  `repoMaxX`), the marker is owned by the player with ball in hand, and `_PlaceBall` acts only on the local
  player's own ball in hand (M5).
- Equivalent rewrites: arrays written in place instead of reallocated, `TriggerPocketBall`'s
  `Vector3.zero + total * diameter * Vector3.zero` is `Vector3.zero`, the bonk's 3 s hold uses
  `SendCustomEventDelayedSeconds` on the table, the falling ball's velocity is in table space.

Rule shots found no parity bugs, so M6 changes no runtime code.

Screenshots: the 8-ball, 9-ball, Korean 4-ball and three-cushion racks after starting a game (M6 scratch folder).

## M7: multi-table performance

### What was measured, and how

- **Gas** (the runtime's unit: one Wasm instruction or one host call; a script call chain traps past 200,000) is
  measured outside Unity: the stc-compiled modules run in WACS 0.16.14 (the runtime's interpreter) with a fake host
  adapted from `stc.Tests/TestSupport.cs`, steps counted as `WacsInstance.Run` does (nested `st_call` charged to the
  caller, `RaycastAll` 300 + 20 per hit). Maths members are real and Unity side effects are stubs, so gas is exact and
  wall time understates the app. The bench is not in the repo (M7 scratch folder); it builds against a copy of
  `Tools/StageTimeScriptCompiler` and reads the stc output.
- **Editor Mono time, GC and physics steps** come from `Tools~/BilliardsPerfHarness.cs` in
  `Assets/Scenes/BilliardsPerf.unity` (eight tables in a grid, 4.2 × 3.6 m apart). Enter Play Mode, then run `Prepare`
  (fixes `deltaTime` at 1/72 s) and `Run`. It activates 1, 2, 4 and 8 tables and, frame by frame, calls every table's,
  menu's and view's `Update`, then every table's and cue's `LateUpdate`. `Independence` checks that each table has its
  own camera, HUD, menu, cues and synced arrays, and that a break on table 1 leaves the other seven unchanged to the
  bit (8 tables, 0 failures). The local preview runs scripts as Mono C#, so these times are not the app's Wasm times.
- Scenarios: idle (tables locked in their menus), in-game idle (practice 8-ball, cue ball placed, at rest, nobody
  holding a cue), mid-break (10 m/s break from the head spot, every active table at once, until all balls stop) and a
  hitch frame (accumulator at the 0.1 s desktop cap).

### Gas per frame, one table (after the M7 early-outs)

Table `Update` + `LateUpdate`, menu `Update`, two cue `LateUpdate`, view `Update`:

| State | Table | Menu | 2 cues | View | Total |
|---|---|---|---|---|---|
| Menus, desktop player | 31 | 55 | 259 | 37 | 382 |
| Menus, VR player | 31 | 55 | 259 | 10 | 355 |
| In game at rest, nobody holding (desktop / VR) | 1,435 | 55 | 339 | 37 / 10 | 1,866 / 1,839 |
| In game, aiming at the cue ball (guideline, 2 ray hits) | 2,758 | 55 | 339 | 37 / 10 | 3,189 / 3,162 |
| VR, cue held with both hands, aiming | 2,758 | 55 | 400 | 10 | 3,223 |

Before M7 the table alone used 635 gas a frame in the menus and 1,458 in a game at rest.

Break, all scripts (20 m/s unless stated):

| Case | Physics steps | Max steps / frame | Mean gas / frame | Max gas / frame | Share of cap |
|---|---|---|---|---|---|
| 72 fps | 531 | 2 | 13,033 | 26,999 | 13.5% |
| 72 fps, 10 m/s | 568 | 2 | 11,054 | 33,105 | 16.6% |
| Every frame at the desktop cap (0.1 s) | 532 | 7 | 76,157 | 97,163 | 48.6% |
| Every frame at the Quest cap (0.05 s) | 532 | 4 | 44,002 | 56,346 | 28.2% |
| One step per frame | 530 | 1 | 11,849 | 16,026 | 8.0% |

A physics step costs 14,000-17,000 gas at the densest moment of a break. The strike event costs 4,415, and the frame
that runs the end-of-turn rules 22,803 at 72 fps (65,403 at the cap). The desktop cap gives 7 steps, not 8, because
float rounding leaves the 8th step's time for the next frame (VRCBCE's accumulator). Even 8 steps would stay near
130,000 gas. Tables never share a call chain, so the cap applies per table and does not shrink with more tables.

Wall time in the bench (.NET 8 JIT, this PC): 9.6 ns per gas step, and 0.84 µs for one `st_call` round trip (cue →
`table.CueState`). The SDK measured 23 ns per step for WACS under the Editor's Mono.

### Editor Mono, per frame (µs, `BilliardsPerfHarness.Run`)

Values are for 1 / 2 / 4 / 8 tables.

| Scenario | Per table | All tables (mean) | Worst frame | Physics steps / frame | GC bytes / frame |
|---|---|---|---|---|---|
| Idle | 0.8 / 0.8 / 0.7 / 0.7 | 0.8 / 1.5 / 3.0 / 5.9 | 13 / 9 / 17 / 47 | 0 | 0 |
| In-game idle | 2.0 / 2.0 / 2.0 / 2.0 | 2.0 / 4.1 / 8.1 / 16.2 | 9 / 10 / 46 / 86 | 0 | 0 |
| Mid-break | 7.7 / 7.2 / 7.9 / 7.8 | 7.7 / 14.4 / 31.6 / 62.6 | 56 / 135 / 600 / 606 | 1.0-1.1 (max 2) | 0 / 0 / 34 / 66 |
| Hitch frame | 66 / 100 / 84 / 83 | 66 / 200 / 335 / 668 | same as the mean | 7 | 0 |

Cost scales linearly with the number of tables. The only allocations are the strings of the end-of-turn frames
(scores, menu texts). Steady frames allocate nothing.

### Early-outs (behaviour unchanged)

| Where | Before | Now |
|---|---|---|
| `BilliardsTable.LateUpdate` moved the 16 shadows to their balls every frame, also in the menus | 635 gas in the menus | In the menus, only after a layout (`WriteBallTransforms` and `PlaceSunkBallsIntoRestingPlace` set `shadowsDirty`) or while a pocketed ball falls under Unity physics (`fallingBalls`, set where a ball turns non-kinematic and cleared where it turns kinematic). In a game, every frame as before. 31 gas in the menus |
| `BilliardsTable.Update` called `SetColor` on the table material every frame | 1 host call | Only when the colour changed (exact compare; only this line sets it) |
| `BilliardsTable.Update` cleared the shot clock's text and fill every frame without a timer | 2 host calls | Once after the timer stops (`isTimerShown`), retried until the menu's widgets are known |
| `BilliardsCue.LateUpdate` read `otherHand.TargetPosition`, a call into the other script, every frame | `st_call` | `otherPickup.IsHeld ? otherHand.TargetPosition : targetTransform.position`, the same value: the lock counts only while the grip is held, and `otherPickup` is the offhand's pickup |
| `BilliardsDesktopView.Update` read `table.CanEnterDesktopView` every frame | `st_call` | Skipped for a VR player outside the view. The property is false in VR; the view reads VR in `Start` and `OnInputMethodChanged`, as the table does |

Checks: the 240-check `BilliardsSyncHarness` passes (0 failures). Five break scenarios run in the bench on the M6 and
M7 modules end with the same ball positions to the last bit (`float` printed with "R").

Left as they are, because they are VRCBCE behaviour or there is no signal to skip on: the cues read `table.CueState`
every frame (about 130 gas each in the menus; the table can't call them, see "SDK gaps"); the menu's in-game panel
turns to the player's head every frame (55 gas); and in a game the table writes the 16 ball transforms and checks the
cue tip every frame (VRCBCE). With re-entrant cross-script calls (WP5) the cues could stop polling.

### Guideline for creators

Assumption: WACS on Quest (IL2CPP, ARM) runs at about 70 ns per gas step. That is 3 times the Editor's Mono (23 ns)
and 7 times this PC's .NET 8 JIT. Add about 30% for the Unity side of the host calls. Per table on Quest this gives:

- about 0.03 ms in the menus;
- 0.15-0.25 ms in a game at rest or while aiming;
- about 1 ms a frame while its balls roll;
- up to 4 ms in a frame that hits the 0.05 s cap (56,346 gas).

A realistic four-table world, with one break at a time and three tables aiming, uses about 2 ms of script time a
frame. Four simultaneous breaks use about 4.7 ms.

**Recommendation: up to 4 tables per world on Quest, and 8 on PC.** This hasn't been measured on a headset yet. The
README's Performance section has the creator-facing version. The tables also count towards these per-world limits:
about 40 `renderer.material` copies per table (1,024 per world, so 25 tables), and one physics query a frame per aiming
table (256 per world, 96 on the Low tier).

### Quest checklist (for someone with a headset)

21. **Frame time, Quest 2 and Quest 3.** Build `Assets/Scenes/BilliardsPerf.unity`, or the demo with four tables.
    Use the StageTime script profiler or OVR Metrics to record script time per frame with 1, 2, 4 and 8 tables, in
    three states: all in their menus, all in a practice game at rest, then all breaking at once (several players, or
    one player breaking at each table quickly). Compare with the estimate above (0.03 / 0.2 / 1 ms per table) and
    correct the README's guideline.
22. **Hitch.** During a 4-table break, force a long frame (open StageTime's menu). Check the log shows no script trap
    and the balls end where the PC client's do.
23. **Gas.** Check the runtime logs no gas trap for the table during a 20 m/s break at the Quest cap (bench: 56,346).

## M8: package docs

The package README is written for creators: install, adding tables, the configurable fields, controls per platform,
the modes, limitations, performance and troubleshooting. `THIRD-PARTY-NOTICES.md` (renamed from `THIRD_PARTY.md`)
holds VRCBCE's licence verbatim, the credits and the asset licences. `package.json` has keywords, the repository,
documentation links and a Demo Scene sample (`Samples~/Demo Scene`: a copy of `Assets/Scenes/BilliardsDemo.unity` and
its floor material with new GUIDs).

## M10: walk into the table (Walkthrough layer)

Players used to bump into the table's colliders. Making them triggers (reverted, `7ce7a05`) lost the solid table
that pocketed balls fall into. SDK 0.5.0 adds world layers instead: layer 17 is Walkthrough, which players pass through
and everything else hits (see the StageTime repo's `docs/features/stagetime-sdk-internals.md` §7).

- Prefab: every enabled solid collider is on 17 (68: the `table` mesh, the 24 `Colliders` boxes, the 27
  `table collider/table_col.*` meshes and the 16 balls).
  Triggers (buttons, sensor, marker, grips) stay on Default. Renderers keep their layers.
- `BilliardsTable`: `HandleCueBallOffTable` puts the cue ball on Default before it flies (it hits players, for
  `BilliardsCueBall`'s bonk) and the three places that make it kinematic again put it back on 17. Pocketed balls fall
  on 17 (Walkthrough collides with Walkthrough). The simulation doesn't use Unity physics, so results are unchanged.
- `ProjectSettings/TagManager.asset`: layer 17 named Walkthrough (Fix Project Setup does it in creator projects).

Tests (2026-11-28, SDK 0.5.0 preview tarball built from `feature/billiards-sdk`):

- `BilliardsSyncHarness`: 242 checks, 0 failures.
- Cue ball off the table (forced through `HandleCueBallOffTable`): layer 0 and not kinematic; after a reset every
  table's cue ball is on 17 and kinematic.
- World build (`BilliardsDemo`, Windows): no reserved-layer warnings. Loaded in the StageTime Editor: 136 solid
  colliders on app layer 20 (`WorldWalkthrough`, two tables). The player's CharacterController walked 2.00 m from 2 m outside
  into table A's centre; the same walk against a Default wall stopped after 0.67 m; the floor still held the player;
  a ray at table height (triggers ignored) hit a rail on layer 20.
- Not tested: a headset, two clients, and a real off-table shot bonking a player in the app.

SDK sync (2026-11-28): the app branch merged main's input devices, so the cue, desktop view and table use
`OnInputDeviceChanged` and `StageTimeInput.method` (`Keyboard` was `KeyboardAndMouse`), and the harness's `FakePickup`
implements `PickUp(STInputHand)`. Harness 242/0 and the demo world loads in StageTime with every active script started.

