# Changelog

All notable changes to this package are documented here.

## [0.1.0] - 2026-12-02

- Package skeleton: VRCBCE main table, balls (8/9-ball and 4-ball sets), cues, sounds, M.O.O.N menu skin and
  Calistoga font, rebuilt for URP.
- `Prefabs/BilliardsTable.prefab`: the VRCBCE table hierarchy.
- Scripts: `BilliardsTable` (VRCBCE's game state, rules for 8-ball, 9-ball, 4-ball and three-cushion, physics,
  sounds and networking, in table space), `BilliardsMenu` (the M.O.O.N menu) and `BilliardsPlayerSensor`, wired
  into the prefab.
- Requires StageTime World SDK 0.5.0 (was 0.4.1).
- Networking: snapshots are written once per frame after every change (as Udon serializes), identified by sequence
  and writer so two players acting at once converge, applied by late joiners (mid-game and mid-shot) without a fresh
  rack, and the master handles a player or owner who leaves. The shot clock always ends a timed-out turn.
- The guideline ends at the first ball or rail (ShotGuideController); carom cue balls swap meshes per turn; +1 / -1
  particles appear at the ball.
- VR cue strikes use the frame time (VRCBCE's fixed time step equals it in VRChat but is 0.02 s in StageTime).
- Simulation cap per frame: 0.1 s on desktop, 0.05 s elsewhere (VRCBCE's PC and Quest values).
- Fixed: a player who left in the menus kept their slot (VRCBCE compared the id with slot numbers).
- Cues (`BilliardsCue`, `BilliardsCueOffhand`): two `STPickup` grips per cue; in VR the cue is held two-handed,
  the trigger arms the shot and the other-hand trigger locks the aim point; access by team for the whole game,
  respawned at game over; haptics on the hit.
- Desktop and phone aiming (`BilliardsDesktopView`): each table's `STCamera` looks down the cue as VRCBCE's desktop
  mode did; the mouse, right stick or a swipe aims and tilts, WASD or the move stick sets spin, holding Use charges
  (`Pow(force * 2, 1.4) * 7` m/s). World-space HUD with shot power, cue tilt, spin and controls per input method.
- Ball in hand: the marker is a pickup (`BilliardsMarker`); desktop and phone players can also place the cue ball
  in the view.
- The cue ball's bonk when it flies into a player (`BilliardsCueBall`).
- Players can walk into the table: its solid colliders and balls are on the Walkthrough layer (17, SDK 0.5.0), which
  players pass through while balls, pickups, lasers and the guideline still hit it. The cue ball flies off the table on
  Default so it still bonks players.
- M5 review: the held marker is read in world space; dropping it sends `_PlaceBall`, which only the player with
  ball in hand can act on; a touch tap in the desktop view doesn't shoot; the view closes when its camera isn't
  shown; the bridge lock needs a holder; a cue respawn isn't lost when the grips' owner left (the master takes
  them); VR strike speed uses the time of the frame that moved the tip, capped at 20 m/s, and only on the local
  turn; watchers' cue balls follow the synced marker with the kitchen limit from synced state; VR is re-read when
  the input method changes; the cues read the table once a frame (`CueState`).
- Fixed: a reset on team 2's turn ran as a turn change (VRCBCE's order), so the players stayed and no reason
  showed. A late joiner after a game sees the last game's table and result, not the starting rack.
- M6 rules parity: a rules checklist for every mode (8-ball, 9-ball, Japanese and Korean 4-ball, three-cushion,
  practice, teams, timer, menu options) checked against VRCBCE's rules, transcribed verbatim into the harness as an
  oracle (random end-of-turn states, every carom collision sequence, and deterministic shots). No differences in the
  rules; no code changes.
- M7 performance: per-frame work skipped where it changes nothing. In the menus the ball shadows move only after a
  layout or while a pocketed ball still falls (table: 635 → 31 gas a frame); the table colour and the cleared shot
  clock are set only when they change; the cues read the second grip's transform instead of calling its script
  unless it is held; the desktop view doesn't poll the table for a VR player. Physics and rules unchanged
  (bit-identical breaks, 240 harness checks pass).
- Performance guidance: up to 4 tables per world on Quest, 8 on PC (README, "Performance"). Worst script call:
  97,163 gas (49% of the 200,000 cap), a desktop frame at the 0.1 s simulation cap during a break.
- `Tools~/BilliardsPerfHarness.cs` and `Assets/Scenes/BilliardsPerf.unity` (eight tables) measure per-frame cost for
  1, 2, 4 and 8 tables and check that tables are independent.
- M8 docs: creator README (install, configuration, controls, modes, limitations, performance, troubleshooting),
  `THIRD-PARTY-NOTICES.md` (was `THIRD_PARTY.md`) with VRCBCE's licence and credits, package metadata (keywords,
  repository, documentation links) and a Demo Scene sample.
