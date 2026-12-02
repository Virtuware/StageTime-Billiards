// Play Mode test harness for BilliardsTable: an 8-ball regression on one table and the networking logic between
// several tables (with the cue access and ball in hand each client derives), which stand in for clients. The local preview has one offline player and no network, so the
// harness plays the network: it copies a table's [Synced] fields into another table and calls its OnDeserialization,
// as StageTime does when the owner's words arrive. Each table gets its own player id (the writer id).
//
// Editor-only and outside the compiled package (Tools~ is ignored by Unity); nothing in the shipped scripts knows
// about it. Open Assets/Scenes/BilliardsDemo.unity, enter Play Mode, then (two calls: Start runs between them):
//   unity command script run --project-path <project> --file Packages/com.stagetime.billiards/Tools~/BilliardsSyncHarness.cs --entry BilliardsSyncHarness.Spawn
//   unity command script run --project-path <project> --file Packages/com.stagetime.billiards/Tools~/BilliardsSyncHarness.cs --entry BilliardsSyncHarness.Run
// Run includes the M6 rules checks (VRCBCE rules oracle, random states, carom collision sequences, rule shots); they
// also run alone with --entry BilliardsSyncHarness.Rules (after Spawn).
// The harness drives the tables synchronously (AdvancePhysicsStep until the balls settle, LateUpdate to send), so
// results don't depend on the frame rate.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class BilliardsSyncHarness
{
    private const string PrefabPath = "Packages/com.stagetime.billiards/Prefabs/BilliardsTable.prefab";
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string[] LateJoiners = { "Harness Late Joiner C", "Harness Late Joiner D", "Harness Late Joiner E", "Harness Late Joiner F" };

    private static StringBuilder log;
    private static int failures;
    private static int checks;

    /// <summary>Adds the late-joiner tables (their Start runs on the next frame).</summary>
    public static string Spawn()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        for (int i = 0; i < LateJoiners.Length; i++)
        {
            GameObject old = GameObject.Find(LateJoiners[i]);
            if (old != null) Object.Destroy(old);
            GameObject table = Object.Instantiate(prefab, new Vector3(-8f - 4f * i, 0f, 8f), Quaternion.Euler(0f, 30f * i, 0f));
            table.name = LateJoiners[i];
        }
        return "spawned " + LateJoiners.Length + " late joiners";
    }

    public static string Run()
    {
        log = new StringBuilder();
        failures = 0;
        checks = 0;
        try
        {
            BilliardsTable a = Table("BilliardsTable A");
            BilliardsTable b = Table("BilliardsTable B");
            SetPlayer(a, 1);
            SetPlayer(b, 2);
            Fresh(a);
            Fresh(b);
            Regression(a);
            Fresh(a);
            Fresh(b);
            SyncTests(a, b);
            Fresh(a);
            Fresh(b);
            ReviewTests(a, b);
            Fresh(a);
            Fresh(b);
            ResetTests(a, b);
            Fresh(a);
            Fresh(b);
            RulesTests(a);
        }
        catch (Exception e)
        {
            failures++;
            log.AppendLine("EXCEPTION " + e);
        }
        log.Insert(0, $"{checks} checks, {failures} failures\n");
        return log.ToString();
    }

    /// <summary>Only the rules checks (M6): the oracle comparisons and the deterministic rule shots on table A.</summary>
    public static string Rules()
    {
        log = new StringBuilder();
        failures = 0;
        checks = 0;
        try
        {
            BilliardsTable a = Table("BilliardsTable A");
            SetPlayer(a, 1);
            Fresh(a);
            RulesTests(a);
        }
        catch (Exception e)
        {
            failures++;
            log.AppendLine("EXCEPTION " + e);
        }
        log.Insert(0, $"{checks} checks, {failures} failures\n");
        return log.ToString();
    }

    // ------------------------------------------------------------------ M6: rules parity with VRCBCE (one table, practice)
    //
    // Three layers, all against VRCBCE 1.6.0b3's rules transcribed verbatim in Vrcbce (below):
    //  1. Fuzz: random end-of-turn states per mode run through BilliardsTable.HandleEndOfTurn and Vrcbce.HandleEndOfTurn.
    //  2. Carom scoring: every collision sequence (and cushion count) through HandleBallCollision and Vrcbce's.
    //  3. Deterministic shots: ball positions and velocities set directly, shot with _DebugShoot (or an injected cue ball
    //     velocity), simulated, then the rules run on both the table and Vrcbce from the same settled state, and the
    //     result is checked against the expected VRCBCE outcome.

    private const int M8 = 0, M9 = 1, MKorean = 2, MJapanese = 3, M3C = 4;
    private static readonly Vector3 Diag = new Vector3(0.70710678f, 0f, 0.70710678f);
    private static readonly Vector3 CornerObject = new Vector3(0.95f, 0f, 0.5f); // pots into (+x, +z) at 45 degrees

    private static void RulesTests(BilliardsTable t)
    {
        RulesFuzz(t);
        CaromScoringSequences(t);
        EightBallRules(t);
        NineBallRules(t);
        JapaneseRules(t);
        KoreanRules(t);
        ThreeCushionRules(t);
        GeneralRules(t);
        Fresh(t);
    }

    // ---- 1. fuzz

    private static void RulesFuzz(BilliardsTable t)
    {
        Section("rules fuzz: HandleEndOfTurn vs VRCBCE on random states");
        var rng = new System.Random(6);
        int[] counts = { 3000, 2000, 1000, 1000, 1000 };
        for (int mode = 0; mode < 5; mode++)
        {
            NewGame(t, mode);
            int mismatches = 0;
            string first = "";
            for (int n = 0; n < counts[mode]; n++)
            {
                RandomEndOfTurnState(t, mode, rng);
                Vrcbce o = Vrcbce.From(t);
                o.HandleEndOfTurn();
                Invoke(t, "HandleEndOfTurn");
                string diff = o.Diff(t);
                if (diff == "") continue;
                mismatches++;
                if (first == "") first = diff;
            }
            Check($"mode {mode}: {counts[mode]} random end-of-turn states agree with VRCBCE" + (first == "" ? "" : " (first: " + first + ")"), mismatches == 0);
            Settle(t);
        }
    }

    private static void RandomEndOfTurnState(BilliardsTable t, int mode, System.Random rng)
    {
        bool R(double p) => rng.NextDouble() < p;
        bool[] old = new bool[16];
        bool[] now = new bool[16];
        Vector3[] pos = Balls(t);
        bool carom = mode >= MKorean;
        bool team2 = R(0.5);
        bool open = mode != M8 || R(0.4); // isOpen is only ever false in 8-ball
        bool team2Blue = R(0.5);
        if (mode == M8 || mode == M9)
        {
            int last = mode == M8 ? 15 : 9;
            for (int i = 1; i < 16; i++) old[i] = i > last || R(0.3);
            if (mode == M8 && R(0.3))
            {
                // a cleared group, so the 8 decides the game
                bool clearBlue = R(0.5);
                for (int i = clearBlue ? 2 : 9; i <= (clearBlue ? 8 : 15); i++) old[i] = true;
                old[1] = false;
            }
            for (int i = 0; i < 16; i++) now[i] = old[i] || (i >= 1 && R(0.15));
            now[0] = R(0.15);
            if (R(0.25)) now[mode == M8 ? 1 : 9] = true;
            for (int i = 0; i < 16; i++) pos[i] = new Vector3(Rand(rng, -1f, 1f), 0f, Rand(rng, -0.6f, 0.6f));
        }
        else
        {
            for (int i = 0; i < 16; i++) old[i] = now[i] = !(i == 0 || i == 2 || i == 9 || (mode != M3C && i == 3));
            Vector3[] spots =
            {
                new Vector3(-t.SPOT_CAROM_X, 0f, 0f), new Vector3(t.SPOT_CAROM_X, 0f, 0f), new Vector3(-t.SPOT_POSITION_X, 0f, 0f),
                new Vector3(t.SPOT_POSITION_X, 0f, 0f), Vector3.zero
            };
            foreach (int i in new[] { 0, 2, 3, 9 })
                pos[i] = R(0.5) ? spots[rng.Next(spots.Length)] + new Vector3(Rand(rng, -0.04f, 0.04f), 0f, Rand(rng, -0.04f, 0.04f))
                                : new Vector3(Rand(rng, -1f, 1f), 0f, Rand(rng, -0.6f, 0.6f));
        }
        int firstHit = 0;
        if (!R(0.1))
        {
            var candidates = new List<int>();
            for (int i = 1; i < 16; i++) if (!old[i]) candidates.Add(i);
            if (candidates.Count > 0) firstHit = candidates[rng.Next(candidates.Count)];
        }

        Set(t, "gameMode", mode);
        Set(t, "isGameInMenus", false);
        Set(t, "oldIsGameInMenus", false);
        Set(t, "oldGameID", Get<uint>(t, "gameID"));
        Set(t, "isTableLocked", false);
        Set(t, "player1ID", 1);
        Set(t, "player2ID", 0);
        Set(t, "player3ID", 0);
        Set(t, "player4ID", 0);
        Set(t, "isGameModePractice", true);
        Set(t, "isGameOver", false);
        Set(t, "gameWasReset", false);
        Set(t, "isTeam2Winner", R(0.5));
        Set(t, "isFoul", false);
        Set(t, "isPlayerAllowedToPlay", false);
        Set(t, "turnIsRunning", false);
        Set(t, "isSimulatedByUs", true);
        Set(t, "isTeam2Turn", team2);
        Set(t, "oldIsTeam2Turn", team2);
        Set(t, "isOpen", open);
        Set(t, "oldOpen", open);
        Set(t, "isTeam2Blue", team2Blue);
        Set(t, "_isGameBreak", R(0.3));
        Set(t, "turnID", (uint)rng.Next(0, 50));
        Set(t, "firstHitBallThisTurn", firstHit);
        Set(t, "secondBallHitThisTurn", R(0.5) ? 0 : 2);
        Set(t, "cushionsHitThisTurn", rng.Next(0, 5));
        Set(t, "isMadePoint", carom && R(0.4));
        Set(t, "isMadeFoul", mode == MKorean && R(0.3));
        Set(t, "fourBallCueLeftTable", carom && R(0.3));
        int[] scores = Get<int[]>(t, "scores");
        scores[0] = R(0.3) ? 10 : rng.Next(0, 11);
        scores[1] = R(0.3) ? 10 : rng.Next(0, 11);
        Array.Copy(now, Get<bool[]>(t, "ballsArePocketed"), 16);
        Array.Copy(old, Get<bool[]>(t, "oldBallsArePocketed"), 16);
    }

    private static float Rand(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

    // ---- 2. carom scoring sequences

    private static void CaromScoringSequences(BilliardsTable t)
    {
        Section("carom scoring: every collision sequence vs VRCBCE");
        foreach (int mode in new[] { MKorean, MJapanese, M3C })
        {
            NewGame(t, mode);
            int[] balls = mode == M3C ? new[] { 2, 9 } : new[] { 2, 3, 9 };
            int maxLength = mode == M3C ? 4 : 5;
            int cases = 0, mismatches = 0;
            string first = "";
            var seq = new List<int>();
            var cushions = new List<int>();
            void Run()
            {
                foreach (bool team2 in new[] { false, true })
                foreach (bool isBreak in mode == M3C ? new[] { false, true } : new[] { false })
                foreach (int start in mode == M3C ? new[] { 0, 9 } : new[] { 0, 9, 10 })
                {
                    cases++;
                    Set(t, "isTeam2Turn", team2);
                    Set(t, "_isGameBreak", isBreak);
                    Set(t, "firstHitBallThisTurn", 0);
                    Set(t, "secondBallHitThisTurn", 0);
                    Set(t, "thirdBallHitThisTurn", 0);
                    Set(t, "isMadePoint", false);
                    Set(t, "isMadeFoul", false);
                    int[] s = Get<int[]>(t, "scores");
                    s[0] = start;
                    s[1] = start;
                    Array.Clear(Get<Vector3[]>(t, "currentBallVelocities"), 0, 16);
                    Vrcbce o = Vrcbce.From(t);
                    for (int k = 0; k < seq.Count; k++)
                    {
                        Set(t, "cushionsHitThisTurn", cushions[k]);
                        o.cushionsHitThisTurn = cushions[k];
                        Invoke(t, "HandleBallCollision", 0, seq[k], Vector3.zero);
                        o.HandleBallCollision(0, seq[k]);
                    }
                    string diff = o.Diff(t, true);
                    if (diff == "") continue;
                    mismatches++;
                    if (first == "") first = "[" + string.Join(",", seq) + "] cushions [" + string.Join(",", cushions) + "] " + diff;
                }
            }
            void Grow(int minCushion)
            {
                Run();
                if (seq.Count == maxLength) return;
                foreach (int b in balls)
                {
                    for (int c = minCushion; c <= (mode == M3C ? 4 : minCushion); c++)
                    {
                        seq.Add(b);
                        cushions.Add(c);
                        Grow(c);
                        seq.RemoveAt(seq.Count - 1);
                        cushions.RemoveAt(cushions.Count - 1);
                    }
                }
            }
            Grow(0);
            Check($"mode {mode}: {cases} collision sequences score as in VRCBCE" + (first == "" ? "" : " (first: " + first + ")"), mismatches == 0);
        }
    }

    // ---- 3. deterministic shots

    private static void EightBallRules(BilliardsTable t)
    {
        Section("8-ball rules");
        NewGame(t, M8);
        Check("break: ball in hand behind the head string (kitchen x <= -SPOT_POSITION_X)", t.IsLocalBallInHand && Mathf.Approximately(MaxX(t), -t.SPOT_POSITION_X));
        t.debugCuePlacement = new Vector3(0.3f, 0f, 0.2f);
        t._DebugPlaceCueBall();
        Send(t);
        Check("break: a placement past the head string is clamped to it", Approx(Balls(t)[0], new Vector3(-t.SPOT_POSITION_X, 0f, 0.2f)) && !Get<bool>(t, "isRepositioningCueBall"));
        Check("open table at the start", Get<bool>(t, "isOpen"));

        // 8 on the break: loss.
        Pool(t, M8, true, false, false);
        Set(t, "_isGameBreak", true);
        Put(t, 1, new Vector3(-0.95f, 0f, 0.5f));
        Shot(t, new Vector3(-0.95f + 0.177f, 0f, 0.5f - 0.177f), 135f, 2.5f);
        SettleRules(t, "8 on the break");
        Check("8 on the break: the breaker loses (team 2 wins, by foul)", Over(t) && Get<bool>(t, "isTeam2Winner") && Get<bool>(t, "isFoul"));

        // Open table: the first group pocketed is the shooter's.
        Pool(t, M8, true, false, false);
        Pot(t, 2);
        SettleRules(t, "open, team 1 pots a blue");
        Check("open, team 1 pots a blue: groups assigned (team 1 blue), table closed", !Get<bool>(t, "isOpen") && !Get<bool>(t, "isTeam2Blue"));
        Check("... and team 1 shoots again (no foul, same turn id)", Continues(t, false));
        Check("score: team A (team 1) shows 1 blue", t.poolMenu.teamAScores.Length == 0 || t.poolMenu.teamAScores[0].text == "1");

        Pool(t, M8, true, true, false);
        Pot(t, 10);
        SettleRules(t, "open, team 2 pots an orange");
        Check("open, team 2 pots an orange: team 2 orange (isTeam2Blue false), team 2 continues", !Get<bool>(t, "isOpen") && !Get<bool>(t, "isTeam2Blue") && Continues(t, true));

        Pool(t, M8, true, false, false, 10);
        Pot(t, 2);
        SettleRules(t, "open, equal groups");
        Check("open with one orange already down, pot a blue (1 v 1): still open, shooter continues", Get<bool>(t, "isOpen") && Continues(t, false));

        Pool(t, M8, true, false, false);
        Put(t, 1, new Vector3(0.3f, 0f, 0f));
        Shot(t, Vector3.zero, 0f, 1f);
        SettleRules(t, "open, 8 first");
        Check("open, first contact the 8: foul, turn passes, ball in hand anywhere", Fouled(t, true));
        Vector3 eight = Balls(t)[1];
        t.debugCuePlacement = eight;
        t._DebugPlaceCueBall();
        Check("ball in hand: can't place the cue ball touching a ball", Get<bool>(t, "isRepositioningCueBall"));
        t.debugCuePlacement = new Vector3(0.9f, 0f, -0.3f);
        t._DebugPlaceCueBall();
        Send(t);
        Check("ball in hand: placed anywhere after a foul (x 0.9, past the head string)", !Get<bool>(t, "isRepositioningCueBall") && Approx(Balls(t)[0], new Vector3(0.9f, 0f, -0.3f)));

        Pool(t, M8, false, false, false);
        Shot(t, Vector3.zero, 270f, 1f);
        SettleRules(t, "no contact");
        Check("no ball hit: foul", Fouled(t, true));

        Pool(t, M8, false, false, false);
        Shot(t, CornerObject, 45f, 2f);
        SettleRules(t, "scratch");
        Check("scratch (cue ball pocketed): foul, cue ball back on the table", Fouled(t, true) && !Get<bool[]>(t, "ballsArePocketed")[0]);

        Pool(t, M8, false, false, false);
        Inject(t, new Vector3(1.06f, 0.05f, 0f), new Vector3(4f, 1f, 0f));
        SettleRules(t, "cue ball off the table");
        Check("cue ball off the table: foul, cue ball back at the centre with ball in hand", Fouled(t, true) && Approx(Balls(t)[0], Vector3.zero));

        Pool(t, M8, false, false, false);
        Put(t, 10, new Vector3(0.3f, 0f, 0f));
        Shot(t, Vector3.zero, 0f, 1f);
        SettleRules(t, "wrong group first");
        Check("team 1 blue hits an orange first: foul", Fouled(t, true));

        Pool(t, M8, false, false, false);
        Pot(t, 3);
        SettleRules(t, "own ball");
        Check("team 1 blue pots a blue: continues", Continues(t, false));

        Pool(t, M8, false, false, false);
        Combo(t, 4, 11);
        SettleRules(t, "own first, opponent's ball down");
        Check("blue first, an orange goes down (combination): turn passes, no foul",
            Get<bool[]>(t, "ballsArePocketed")[11] && Passes(t, true));

        Pool(t, M8, false, false, false);
        Put(t, 5, new Vector3(0.3f, 0f, 0f));
        Shot(t, Vector3.zero, 0f, 1f);
        SettleRules(t, "legal miss");
        Check("legal hit, nothing pocketed: turn passes, no foul, no ball in hand", Passes(t, true) && !Get<bool>(t, "isRepositioningCueBall"));

        Pool(t, M8, false, false, false, 2, 3, 4, 5, 6, 7, 8);
        Put(t, 1, new Vector3(0.3f, 0f, 0f));
        Shot(t, Vector3.zero, 0f, 1f);
        SettleRules(t, "on the 8, miss");
        Check("group cleared, the 8 hit first but not pocketed: foul (VRCBCE counts the 8 as a wrong ball until it drops)", Fouled(t, true));

        Pool(t, M8, false, false, false, 2, 3, 4, 5, 6, 7, 8);
        Pot(t, 1);
        SettleRules(t, "on the 8, pot");
        Check("group cleared, the 8 potted: team 1 wins", Over(t) && !Get<bool>(t, "isTeam2Winner") && !Get<bool>(t, "isFoul"));
        Check("win: the winner text is shown", t.poolMenu.winnerText != null && t.poolMenu.winnerText.text.Contains("wins"));

        NewGame(t, M8);
        Pool(t, M8, false, false, false, 2, 3, 4, 5, 6, 7, 8);
        Put(t, 1, CornerObject);
        ShotSpin(t, CornerObject - 0.177f * Diag, 45f, 2.5f, new Vector2(0f, 0.7f));
        SettleRules(t, "on the 8, pot and scratch");
        bool both = Get<bool[]>(t, "ballsArePocketed")[1];
        Check("group cleared, the 8 potted and the cue ball follows it in: team 2 wins by foul", both && Over(t) && Get<bool>(t, "isTeam2Winner") && Get<bool>(t, "isFoul"));

        NewGame(t, M8);
        Pool(t, M8, false, false, false, 2, 3, 4, 5, 6, 7, 8);
        Combo(t, 12, 1);
        SettleRules(t, "on the 8, wrong ball first");
        Check("group cleared, an orange hit first knocks the 8 in: team 2 wins by foul", Over(t) && Get<bool>(t, "isTeam2Winner") && Get<bool>(t, "isFoul"));

        NewGame(t, M8);
        Pool(t, M8, false, false, false, 2, 3);
        Pot(t, 1);
        SettleRules(t, "early 8");
        Check("8 potted before the group is cleared: team 1 loses", Over(t) && Get<bool>(t, "isTeam2Winner") && Get<bool>(t, "isFoul"));
    }

    private static void NineBallRules(BilliardsTable t)
    {
        Section("9-ball rules");
        NewGame(t, M9);
        bool[] p = Get<bool[]>(t, "ballsArePocketed");
        bool rackOk = true;
        for (int i = 0; i < 16; i++) rackOk &= p[i] == i >= 10;
        Check("rack: balls 1-9 on the table, 10-15 off", rackOk);
        Check("rack: the 1 (index 2) at the apex on the foot spot", Mathf.Abs(Balls(t)[2].x - t.SPOT_POSITION_X) < 0.001f && Mathf.Abs(Balls(t)[2].z) < 0.001f);
        Check("rack: the 9 in the middle of the diamond", Mathf.Abs(Balls(t)[9].x - (t.SPOT_POSITION_X + 2f * t.BALL_PL_Y)) < 0.001f && Mathf.Abs(Balls(t)[9].z) < 0.001f);
        Check("9-ball ball set and the target marker on", t.ballRenderers[2].material.GetTexture(t.uniformBallTexture) == t.sets[3] && t.marker9ball.activeSelf);
        Check("break: ball in hand behind the head string", t.IsLocalBallInHand && Mathf.Approximately(MaxX(t), -t.SPOT_POSITION_X));
        Check("no scores in 9-ball", t.poolMenu.teamAScores.Length == 0 || t.poolMenu.teamAScores[0].text == "");

        Pool(t, M9, true, false, false);
        Pot(t, 2);
        SettleRules(t, "pot the lowest");
        Check("lowest ball (the 1) hit first and potted: continues", Continues(t, false));
        Check("target marker on the new lowest ball (the 2)", Approx(t.marker9ball.transform.localPosition, Balls(t)[3]));

        Pool(t, M9, true, false, false);
        Put(t, 5, new Vector3(0.3f, 0f, 0f));
        Shot(t, Vector3.zero, 0f, 1f);
        SettleRules(t, "wrong ball first");
        Check("not the lowest ball first: foul, ball in hand anywhere", Fouled(t, true));

        Pool(t, M9, true, false, false);
        Combo(t, 2, 9);
        SettleRules(t, "combination on the 9");
        Check("lowest first knocks the 9 in: team 1 wins", Over(t) && !Get<bool>(t, "isTeam2Winner") && !Get<bool>(t, "isFoul"));

        NewGame(t, M9);
        Pool(t, M9, true, false, false);
        Combo(t, 3, 9);
        SettleRules(t, "9 on a foul");
        Check("the 2 hit first (1 still up) knocks the 9 in: team 2 wins by foul (VRCBCE; no respot)", Over(t) && Get<bool>(t, "isTeam2Winner") && Get<bool>(t, "isFoul"));

        NewGame(t, M9);
        Pool(t, M9, true, false, false);
        Combo(t, 2, 5);
        SettleRules(t, "combination, another ball");
        Check("lowest first knocks another ball in: continues", Get<bool[]>(t, "ballsArePocketed")[5] && Continues(t, false));

        Pool(t, M9, true, false, false);
        Put(t, 2, new Vector3(0.3f, 0f, 0f));
        Shot(t, Vector3.zero, 0f, 1f);
        SettleRules(t, "legal miss");
        Check("lowest hit, nothing potted: turn passes, no foul", Passes(t, true));

        Pool(t, M9, true, false, false);
        Shot(t, CornerObject, 45f, 2f);
        SettleRules(t, "scratch");
        Check("scratch: foul", Fouled(t, true));

        Pool(t, M9, true, false, false, 2, 3, 4, 5, 6, 7, 8);
        Check("lowest-ball order: with the 1-7 down the 8 (index 1) is next", Lowest(Get<bool[]>(t, "ballsArePocketed")) == 1);
        Pool(t, M9, true, false, false, 1, 2, 3, 4, 5, 6, 7, 8);
        Check("lowest-ball order: then the 9", Lowest(Get<bool[]>(t, "ballsArePocketed")) == 9);
    }

    private static void JapaneseRules(BilliardsTable t)
    {
        Section("Japanese 4-ball rules");
        NewGame(t, MJapanese);
        CheckCaromRack(t, true);

        int points = TwoBallPoint(t, MJapanese, 3, 0);
        Check("cue ball hits a red, then the other red: +1, shooter continues", points == 1 && Continues(t, false));

        CaromReady(t, MJapanese, false, 0);
        Put(t, 2, new Vector3(0.0f, 0f, 0.03f));
        Shot(t, new Vector3(-0.3f, 0f, 0f), 0f, 2f);
        Vector3 nine = Balls(t)[9];
        SettleRules(t, "one ball");
        Vector3 cueAfter = Get<Vector3[]>(t, "currentBallPositions")[9];
        Check("only one ball hit: no point, turn passes", Get<int[]>(t, "scores")[0] == 0 && Passes(t, true));
        Check("turn passes: the cue balls swap places (the next shooter's ball is index 0)", Approx(Balls(t)[0], nine) && !Approx(cueAfter, new Vector3(-0.3f, 0f, 0f)));

        points = TwoBallPoint(t, MJapanese, 3, 9);
        Check("at 9 points a point wins (target 10)", points == 1 && Over(t) && !Get<bool>(t, "isTeam2Winner"));

        CaromOffTable(t, MJapanese);
    }

    private static void KoreanRules(BilliardsTable t)
    {
        Section("Korean 4-ball rules");
        NewGame(t, MKorean);
        CheckCaromRack(t, true);

        int points = TwoBallPoint(t, MKorean, 3, 0);
        Check("both reds: +1, shooter continues", points == 1 && Continues(t, false));

        points = TwoBallPoint(t, MKorean, 9, 3);
        Check("a red, then the opponent's cue ball: -1 (3 -> 2), turn passes", points == -1 && Passes(t, true));

        points = TwoBallPoint(t, MKorean, 9, 0);
        Check("touching the opponent's cue ball at 0 points: stays 0", points == 0 && Passes(t, true));

        points = TwoBallPoint(t, MKorean, 3, 9);
        Check("at 9 points a point wins (target 10)", points == 1 && Over(t));
    }

    private static void ThreeCushionRules(BilliardsTable t)
    {
        Section("three-cushion rules");
        NewGame(t, M3C);
        bool[] p = Get<bool[]>(t, "ballsArePocketed");
        bool ok = true;
        for (int i = 0; i < 16; i++) ok &= p[i] == !(i == 0 || i == 2 || i == 9);
        Check("rack: three balls (white index 0, red index 9, yellow index 2)", ok);
        Check("rack: white (x +spot, z 0.1825), yellow on the foot spot, red on the head spot",
            Approx(Balls(t)[0], new Vector3(t.SPOT_POSITION_X, 0f, 0.1825f)) && Approx(Balls(t)[2], new Vector3(t.SPOT_POSITION_X, 0f, 0f)) &&
            Approx(Balls(t)[9], new Vector3(-t.SPOT_POSITION_X, 0f, 0f)));
        Invoke(t, "HandleRepositioningCueBall");
        Check("VRCBCE quirk kept: the opening ball in hand clamps the white to the head string", Approx(Balls(t)[0], new Vector3(-t.SPOT_POSITION_X, 0f, 0.1825f)));

        int points = ThreeCushionShot(t, 3, false, 2, 9, 0);
        Check("object ball, three cushions, then the other ball: +1, continues", points == 1 && Continues(t, false));

        points = ThreeCushionShot(t, 1, false, 2, 9, 0);
        Check("second ball before the third cushion: no point, turn passes", points == 0 && Passes(t, true));

        points = ThreeCushionShot(t, 3, true, 9, 2, 0);
        Check("on the break, the red (not the yellow) first: no point even after three cushions", points == 0 && Passes(t, true));

        points = ThreeCushionShot(t, 3, true, 2, 9, 0);
        Check("on the break, the yellow first: +1", points == 1 && Continues(t, false));

        points = ThreeCushionShot(t, 3, false, 2, 9, 9);
        Check("at 9 points a point wins (target 10)", points == 1 && Over(t));

        NewGame(t, M3C);
        CaromReady(t, M3C, false, 0);
        Put(t, 9, new Vector3(-t.SPOT_POSITION_X, 0f, 0f));
        Put(t, 2, new Vector3(0.3f, 0f, -0.4f));
        Inject(t, new Vector3(1.06f, 0.05f, 0.3f), new Vector3(4f, 1f, 0f));
        SettleRules(t, "3C off the table");
        // the cue ball went to the centre (head spot blocked by the red), then the balls swap for the next shooter
        Check("cue ball off the table: head spot blocked by the red, so the centre; no foul, turn passes, balls swap",
            !Get<bool>(t, "isFoul") && Passes(t, true) && Approx(Balls(t)[9], Vector3.zero) && Approx(Balls(t)[0], new Vector3(-t.SPOT_POSITION_X, 0f, 0f)));
    }

    private static void GeneralRules(BilliardsTable t)
    {
        Section("practice, teams, timer and menu options");
        NewGame(t, M8);
        Check("practice (one player): both cues, and every turn is the local player's", Get<bool>(t, "isGameModePractice") && t.IsCueAccessAllowed(0) && t.IsCueAccessAllowed(1));
        Set(t, "isTeam2Turn", true);
        Check("practice: team 2's turn is ours too", IsLocalTurn(t));
        Set(t, "isTeam2Turn", false);

        foreach (int local in new[] { 3, 4 })
        {
            Fresh(t);
            t._SelectTeams();
            Send(t);
            SetPlayer(t, local);
            for (int i = 1; i <= 4; i++) Set(t, "player" + i + "ID", i);
            Invoke(t, "ReadNetworkData");
            Invoke(t, "_StartNewGame");
            Send(t);
            bool team2 = local == 4;
            Check($"teams: player {local} is team {(team2 ? 2 : 1)} (players 1+3 v 2+4), not practice",
                !Get<bool>(t, "isGameModePractice") && Get<bool>(t, "playerIsTeam2") == team2 && t.IsCueAccessAllowed(team2 ? 1 : 0) && !t.IsCueAccessAllowed(team2 ? 0 : 1));
            Check($"teams: player {local} shoots on team {(team2 ? 2 : 1)}'s turn only", IsLocalTurn(t) == !team2);
            SetPlayer(t, 1);
            Settle(t);
            t._EndGame();
            Send(t);
            t._DeselectTeams();
            Send(t);
        }

        NewGame(t, M8);
        PrepareTurn(t);
        Set(t, "timerSecondsPerShot", 10);
        Set(t, "isTimerRunning", true);
        Set(t, "remainingTime", -0.01f);
        bool before = Get<bool>(t, "isTeam2Turn");
        Invoke(t, "HandleTimerCountdown");
        Send(t);
        Check("shot clock runs out: foul, turn passes, ball in hand anywhere", Get<bool>(t, "isFoul") && Get<bool>(t, "isTeam2Turn") != before &&
                                                                       Get<bool>(t, "isRepositioningCueBall") && Mathf.Approximately(MaxX(t), t.tableWidth));
        Fresh(t);

        BilliardsMenu m = t.poolMenu;
        string[] names = { "American 8-Ball", "American 9-Ball", "Korean 4-Ball", "Japanese 4-Ball", "Three Cushion Carom" };
        for (int mode = 0; mode < 5; mode++)
        {
            Invoke(t, "SelectMode", mode);
            Send(t);
            Check($"menu: mode {mode} reads \"{names[mode]}\"", Get<int>(t, "gameMode") == mode && m.gameModeTxt.text == names[mode]);
        }
        t._Select8Ball();
        Send(t);
        while (Get<int>(t, "timerSecondsPerShot") > 0) { t._DecreaseTimer(); Send(t); }
        Check("menu: timer 0 reads \"No Limit\"", m.timer.text == "No Limit");
        t._IncreaseTimer();
        Send(t);
        Check("menu: timer +5 s reads \"5s\"", Get<int>(t, "timerSecondsPerShot") == 5 && m.timer.text == "5s");
        for (int i = 0; i < 20; i++) t._IncreaseTimer();
        Send(t);
        // VRCBCE clamps after RefreshNetworkData, so the presser's menu shows the unclamped 65 until the next refresh
        // (the snapshot and every other client have 60).
        Check("menu: timer clamps at 60 (the presser's menu reads \"65s\" until the next refresh, as in VRCBCE)",
            Get<int>(t, "timerSecondsPerShot") == 60 && Synced<int>(t, "syncTimer") == 60 && m.timer.text == "65s");
        for (int i = 0; i < 20; i++) t._DecreaseTimer();
        Send(t);
        Check("menu: timer floors at 0", Get<int>(t, "timerSecondsPerShot") == 0);
        bool guide = Get<bool>(t, "guideLineEnabled");
        t._SwitchGuideMode();
        Send(t);
        Check("menu: guideline toggles", Get<bool>(t, "guideLineEnabled") == !guide && m.guidelineStatus.text == (!guide ? "Guideline On" : "Guideline Off"));
        t._SwitchGuideMode();
        Send(t);
        t._SwitchTeams();
        Send(t);
        Check("menu: teams toggle reads \"Teams: YES\"", Get<bool>(t, "isTeams") && m.teamsTxt.text == "Teams: YES");
        t._SwitchTeams();
        Send(t);
        Check("menu: and back to \"Teams: NO\"", !Get<bool>(t, "isTeams") && m.teamsTxt.text == "Teams: NO");
    }

    // ---- scenario helpers

    /// <summary>A new practice game in <paramref name="mode"/> on <paramref name="t"/> (player 1 alone).</summary>
    private static void NewGame(BilliardsTable t, int mode)
    {
        Settle(t);
        if (!Get<bool>(t, "isGameInMenus")) { t._EndGame(); Send(t); }
        for (int i = 1; i <= 4; i++) Set(t, "player" + i + "ID", 0);
        if (Get<bool>(t, "isTableLocked")) t._UnlockTable();
        Invoke(t, "SelectMode", mode);
        Send(t);
        t._SignUpAsPlayer1();
        Send(t);
        t._StartGame();
        Send(t);
        Set(t, "introAnimTimer", 0f);
        if (Get<bool>(t, "isGameInMenus")) Fail("could not start mode " + mode);
    }

    /// <summary>
    /// A pool turn ready to shoot: no ball in hand, the given table state, every ball on the table lined up on the left
    /// short rail (Layout) except those the scenario places, <paramref name="down"/> already pocketed.
    /// </summary>
    private static void Pool(BilliardsTable t, int mode, bool open, bool team2Turn, bool team2Blue, params int[] down)
    {
        if (Get<bool>(t, "isGameInMenus")) NewGame(t, mode);
        Ready(t);
        Set(t, "isOpen", open);
        Set(t, "isTeam2Turn", team2Turn);
        Set(t, "isTeam2Blue", team2Blue);
        bool[] p = Get<bool[]>(t, "ballsArePocketed");
        int last = mode == M9 ? 9 : 15;
        for (int i = 0; i < 16; i++) p[i] = i > last;
        foreach (int i in down) p[i] = true;
        Layout(t);
        CopyOld(t);
    }

    private static void CaromReady(BilliardsTable t, int mode, bool team2Turn, int score)
    {
        if (Get<bool>(t, "isGameInMenus")) NewGame(t, mode);
        Ready(t);
        Set(t, "isTeam2Turn", team2Turn);
        int[] s = Get<int[]>(t, "scores");
        s[0] = score;
        s[1] = score;
        // out of the way: the opponent's cue ball and the reds in the far corners
        Put(t, 9, new Vector3(0.95f, 0f, -0.5f));
        Put(t, 2, new Vector3(-0.95f, 0f, -0.5f));
        if (mode != M3C) Put(t, 3, new Vector3(-0.95f, 0f, 0.5f));
        CopyOld(t);
    }

    private static void Ready(BilliardsTable t)
    {
        Settle(t);
        Set(t, "isRepositioningCueBall", false);
        if (t.marker != null) t.marker.SetActive(false);
        Set(t, "isFoul", false);
        Set(t, "isPlayerAllowedToPlay", true);
        Set(t, "_isGameBreak", false);
        Set(t, "isCueOutOfBounds", false);
        Array.Clear(Get<Vector3[]>(t, "currentBallVelocities"), 0, 16);
        Array.Clear(Get<Vector3[]>(t, "currentAngularVelocities"), 0, 16);
    }

    private static void Put(BilliardsTable t, int ball, Vector3 p)
    {
        Balls(t)[ball] = p;
        Get<bool[]>(t, "ballsArePocketed")[ball] = false;
        Get<bool[]>(t, "oldBallsArePocketed")[ball] = false;
    }

    /// <summary>Cue ball at <paramref name="cue"/>, then a centre-ball shot.</summary>
    private static void Shot(BilliardsTable t, Vector3 cue, float angle, float speed) => ShotSpin(t, cue, angle, speed, Vector2.zero);

    private static void ShotSpin(BilliardsTable t, Vector3 cue, float angle, float speed, Vector2 spin)
    {
        PlaceCue(t, cue);
        CopyOld(t);
        t.debugShotAngle = angle;
        t.debugShotElevation = 0f;
        t.debugShotSpeed = speed;
        t.debugShotSpin = spin;
        t._DebugShoot();
        if (!Get<bool>(t, "turnIsRunning")) Fail(t.name + ": the debug shot did not start a turn");
    }

    /// <summary>Starts a turn, then sets the cue ball's position and velocity directly.</summary>
    private static void Inject(BilliardsTable t, Vector3 p, Vector3 v)
    {
        Shot(t, new Vector3(0f, 0f, 0.3f), 0f, 0.5f);
        Balls(t)[0] = p;
        Get<Vector3[]>(t, "currentBallVelocities")[0] = v;
        Get<Vector3[]>(t, "currentAngularVelocities")[0] = Vector3.zero;
    }

    /// <summary>Pots <paramref name="ball"/> in the (+x, +z) corner with a straight 45 degree shot.</summary>
    private static void Pot(BilliardsTable t, int ball)
    {
        Put(t, ball, CornerObject);
        Shot(t, CornerObject - 0.177f * Diag, 45f, 2.5f);
    }

    /// <summary>The cue ball hits <paramref name="first"/>, which hits <paramref name="second"/> into the (+x, +z) corner.</summary>
    private static void Combo(BilliardsTable t, int first, int second)
    {
        Put(t, second, CornerObject);
        Vector3 b = CornerObject - 0.065f * Diag;
        Put(t, first, b);
        Shot(t, b - 0.15f * Diag, 45f, 3f);
    }

    /// <summary>
    /// Settles the turn the way AdvancePhysicsStep does, with the 3 s off-table hold lifted at once, then runs the rules
    /// on the table and on VRCBCE's transcribed rules from the same state and checks they agree.
    /// </summary>
    private static void SettleRules(BilliardsTable t, string label)
    {
        Set(t, "isSimulatedByUs", false);
        int steps = 0;
        secondHitCushions = -1;
        while (Get<bool>(t, "turnIsRunning") && steps < 40000)
        {
            Invoke(t, "AdvancePhysicsStep");
            if (Get<bool>(t, "_preventEndOfTurn")) t._AllowEndOfTurn();
            if (secondHitCushions < 0 && Get<int>(t, "secondBallHitThisTurn") != 0)
            {
                secondHitCushions = Get<int>(t, "cushionsHitThisTurn");
                secondHitFirst = Get<int>(t, "firstHitBallThisTurn");
            }
            steps++;
        }
        if (Get<bool>(t, "turnIsRunning")) Fail(label + ": did not settle");
        lastTurnId = Get<uint>(t, "turnID");
        Vrcbce o = Vrcbce.From(t);
        o.HandleEndOfTurn();
        Set(t, "isSimulatedByUs", true);
        Invoke(t, "HandleEndOfTurn");
        string diff = o.Diff(t);
        Check(label + ": same result as VRCBCE's rules" + (diff == "" ? "" : " (" + diff + ")"), diff == "");
        Send(t);
    }

    /// <summary>The cue ball's cushions when it first hit a second ball in the last SettleRules (-1: never).</summary>
    private static int secondHitCushions, secondHitFirst;

    /// <summary>The turn id before the last SettleRules ran the rules.</summary>
    private static uint lastTurnId;

    private static bool Over(BilliardsTable t) => Get<bool>(t, "isGameInMenus") && Get<bool>(t, "isGameOver") && !Get<bool>(t, "gameWasReset");

    /// <summary>The shooter (team 2 if <paramref name="team2"/>) keeps the table: no foul, same turn id.</summary>
    private static bool Continues(BilliardsTable t, bool team2) =>
        !Get<bool>(t, "isGameInMenus") && !Get<bool>(t, "isFoul") && Get<bool>(t, "isTeam2Turn") == team2 && Get<uint>(t, "turnID") == lastTurnId;

    /// <summary>The turn passed to team 2 (if <paramref name="toTeam2"/>) without a foul.</summary>
    private static bool Passes(BilliardsTable t, bool toTeam2) =>
        !Get<bool>(t, "isGameInMenus") && !Get<bool>(t, "isFoul") && Get<bool>(t, "isTeam2Turn") == toTeam2 && Get<uint>(t, "turnID") == lastTurnId + 1;

    /// <summary>A foul passed the turn to team 2 (if <paramref name="toTeam2"/>), with ball in hand anywhere.</summary>
    private static bool Fouled(BilliardsTable t, bool toTeam2) =>
        !Get<bool>(t, "isGameInMenus") && Get<bool>(t, "isFoul") && Get<bool>(t, "isTeam2Turn") == toTeam2 && Get<uint>(t, "turnID") == lastTurnId + 1 &&
        Get<bool>(t, "isRepositioningCueBall") && t.marker.activeSelf && Mathf.Approximately(MaxX(t), t.tableWidth);

    private static void CheckCaromRack(BilliardsTable t, bool fourBall)
    {
        bool[] p = Get<bool[]>(t, "ballsArePocketed");
        bool ok = true;
        for (int i = 0; i < 16; i++) ok &= p[i] == !(i == 0 || i == 2 || i == 3 || i == 9);
        Check("rack: four balls (cue balls 0 and 9, reds 2 and 3)", ok);
        Check("rack: cue balls on the carom spots, reds on the spots",
            Approx(Balls(t)[0], new Vector3(-t.SPOT_CAROM_X, 0f, 0f)) && Approx(Balls(t)[9], new Vector3(t.SPOT_CAROM_X, 0f, 0f)) &&
            Approx(Balls(t)[2], new Vector3(t.SPOT_POSITION_X, 0f, 0f)) && Approx(Balls(t)[3], new Vector3(-t.SPOT_POSITION_X, 0f, 0f)));
        Check("4-ball set, pocket blockers on, scores 0", t.ballRenderers[2].material.GetTexture(t.uniformBallTexture) == t.sets[2] &&
                                                       t.pocketBlockers.activeSelf && Get<int[]>(t, "scores")[0] == 0 && Get<int[]>(t, "scores")[1] == 0);
    }

    /// <summary>
    /// A half-ball hit on the red (index 2) sends the cue ball on; <paramref name="target"/> is put where the cue ball
    /// goes next (found by running the shot without it). Returns the shooter's score change.
    /// </summary>
    private static int TwoBallPoint(BilliardsTable t, int mode, int target, int score)
    {
        CaromReady(t, mode, false, score);
        Put(t, 2, new Vector3(0.0f, 0f, 0.03f));
        Vector3 cue = new Vector3(-0.3f, 0f, 0f);
        Vector3 at = FindOnPath(t, target, cue, 0f, 2f, Vector2.zero, 0, 0.15f);
        Put(t, target, at);
        Shot(t, cue, 0f, 2f);
        SettleRules(t, $"mode {mode}: 2 then {target}");
        return Get<int[]>(t, "scores")[0] - score;
    }

    /// <summary>A thin hit on <paramref name="first"/>, then <paramref name="second"/> after <paramref name="cushions"/> cushions.</summary>
    private static int ThreeCushionShot(BilliardsTable t, int cushions, bool isBreak, int first, int second, int score)
    {
        NewGame(t, M3C);
        CaromReady(t, M3C, false, score);
        Set(t, "_isGameBreak", isBreak);
        Put(t, first, new Vector3(-0.5f, 0f, -0.30f));
        Put(t, second, new Vector3(0.95f, 0f, 0.5f));
        Vector3 cue = new Vector3(-0.8f, 0f, -0.3f);
        // the cue ball runs at 10 degrees to a 0.05 m (thin) overlap with the first ball, then round the table
        Vector3 at = FindOnPath(t, second, cue, 10f, 4.5f, Vector2.zero, cushions, 0.1f);
        Put(t, second, at);
        Shot(t, cue, 10f, 4.5f);
        Set(t, "_isGameBreak", isBreak);
        SettleRules(t, $"3C: {first} then {second} after {cushions} cushions{(isBreak ? " (break)" : "")}");
        Note($"cue ball hit {secondHitFirst} first; cushions when it reached the second ball: {secondHitCushions}");
        return Get<int[]>(t, "scores")[0] - score;
    }

    /// <summary>
    /// Runs the shot with <paramref name="ball"/> off the table, and returns where the cue ball is once it has hit a ball,
    /// then <paramref name="cushions"/> cushions, and travelled <paramref name="travel"/> m since its last event.
    /// Restores the table afterwards.
    /// </summary>
    private static Vector3 FindOnPath(BilliardsTable t, int ball, Vector3 cue, float angle, float speed, Vector2 spin, int cushions, float travel)
    {
        Vector3[] pos = (Vector3[])Balls(t).Clone();
        bool[] pocketed = (bool[])Get<bool[]>(t, "ballsArePocketed").Clone();
        int[] scores = (int[])Get<int[]>(t, "scores").Clone();
        bool team2 = Get<bool>(t, "isTeam2Turn");
        uint turn = Get<uint>(t, "turnID");

        Get<bool[]>(t, "ballsArePocketed")[ball] = true;
        ShotSpin(t, cue, angle, speed, spin);
        Set(t, "isSimulatedByUs", false);
        Vector3 found = Vector3.zero;
        Vector3 mark = cue;
        int lastCushions = 0;
        int markIndex = 0;
        bool hit = false;
        var path = new List<Vector3>();
        var others = new List<Vector3>();
        var candidates = new List<Vector3>();
        for (int steps = 0; Get<bool>(t, "turnIsRunning") && steps < 40000; steps++)
        {
            Invoke(t, "AdvancePhysicsStep");
            Vector3 p = Balls(t)[0];
            int c = Get<int>(t, "cushionsHitThisTurn");
            path.Add(p);
            bool[] down = Get<bool[]>(t, "ballsArePocketed");
            for (int i = 1; i < 16; i++) if (!down[i]) others.Add(Balls(t)[i]);
            if (!hit && Get<int>(t, "firstHitBallThisTurn") != 0) { hit = true; mark = p; markIndex = path.Count; }
            if (c != lastCushions) { lastCushions = c; mark = p; markIndex = path.Count; }
            if (hit && c >= cushions && (p - mark).magnitude >= travel && Mathf.Abs(p.x) < 1.0f && Mathf.Abs(p.z) < 0.55f &&
                IsClearOfPath(path, markIndex, p))
                candidates.Add(p);
        }
        // the other balls move too: the spot must stay clear of them all shot long
        foreach (Vector3 p in candidates)
        {
            if (IsClearOfPath(others, others.Count, p)) { found = p; break; }
        }
        if (found == Vector3.zero) Fail($"no spot found for ball {ball} (hit {hit}, cushions {lastCushions})");

        Array.Copy(pos, Balls(t), 16);
        Array.Copy(pocketed, Get<bool[]>(t, "ballsArePocketed"), 16);
        Array.Copy(scores, Get<int[]>(t, "scores"), 2);
        Set(t, "isTeam2Turn", team2);
        Set(t, "turnID", turn);
        Set(t, "isMadePoint", false);
        Set(t, "isMadeFoul", false);
        Ready(t);
        return found;
    }

    /// <summary>The cue ball's earlier path (before index <paramref name="until"/>) stays clear of a ball at <paramref name="p"/>.</summary>
    private static bool IsClearOfPath(List<Vector3> path, int until, Vector3 p)
    {
        for (int i = 0; i < until; i++)
        {
            if ((path[i] - p).magnitude < 0.08f) return false;
        }
        return true;
    }

    private static int Lowest(bool[] pocketed) =>
        (int)typeof(BilliardsTable).GetMethod("GetLowestNumberedBall", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { pocketed });

    private static void CaromOffTable(BilliardsTable t, int mode)
    {
        CaromReady(t, mode, false, 0);
        Put(t, 9, new Vector3(0.3f, 0f, 0.3f));
        Put(t, 2, new Vector3(0.6f, 0f, -0.3f));
        Put(t, 3, new Vector3(-0.3f, 0f, -0.3f));
        Inject(t, new Vector3(1.06f, 0.05f, 0.2f), new Vector3(4f, 1f, 0f));
        SettleRules(t, $"mode {mode}: cue ball off the table");
        Check("cue ball off the table: back on its own spot, no foul, turn passes, balls swap",
            !Get<bool>(t, "isFoul") && Passes(t, true) && Approx(Balls(t)[9], new Vector3(-t.SPOT_CAROM_X, 0f, 0f)) && Approx(Balls(t)[0], new Vector3(0.3f, 0f, 0.3f)));

        CaromReady(t, mode, false, 0);
        Put(t, 9, new Vector3(-t.SPOT_CAROM_X, 0f, 0f));
        Put(t, 3, new Vector3(t.SPOT_CAROM_X, 0f, 0f));
        Put(t, 2, new Vector3(0.3f, 0f, -0.3f));
        Inject(t, new Vector3(1.06f, 0.05f, 0.4f), new Vector3(4f, 1f, 0f));
        SettleRules(t, $"mode {mode}: cue ball off the table, both spots blocked");
        Check("both spots blocked: the centre, and a foul flag that gives the next player ball in hand (VRCBCE)",
            Get<bool>(t, "isFoul") && Get<bool>(t, "isTeam2Turn") && Approx(Balls(t)[9], Vector3.zero) && Get<bool>(t, "isRepositioningCueBall"));
    }

    /// <summary>
    /// VRCBCE 1.6.0b3's rules, transcribed from Upstream~ with the logger, sounds, effects, colours and networking taken
    /// out (RefreshNetworkData keeps only its isTeam2Turn write): PoolStateManager.Base.cs HandleEndOfTurn,
    /// OnTurnOverGameWon, OnTurnOverFoul, GetLowestNumberedBall, HandleBallCollision (scoring); EightBall.cs; NineBall.cs;
    /// Carom.cs; ThreeCushionCarom.cs; PoolStateManager.cs IsCueContacting. The table under test feeds it its state.
    /// </summary>
    public class Vrcbce
    {
        public enum GameMode { EightBall, NineBall, KoreanCarom, JapaneseCarom, ThreeCushionCarom }
        private const int NUMBER_OF_SIMULATED_BALLS = 16;

        public GameMode gameMode;
        public bool isOpen, isTeam2Turn, isTeam2Blue, isFoul, isGameInMenus, isTeam2Winner, isGameOver, isPlayerAllowedToPlay, _isGameBreak;
        public bool isMadePoint, isMadeFoul, fourBallCueLeftTable, isSimulatedByUs;
        public bool[] ballsArePocketed, oldBallsArePocketed;
        public int firstHitBallThisTurn, secondBallHitThisTurn, thirdBallHitThisTurn, cushionsHitThisTurn;
        public int[] scores;
        public uint turnID;
        public Vector3[] currentBallPositions;
        public int scoreNeededToWinCarom;
        public float SPOT_POSITION_X, SPOT_CAROM_X, BALL_DIAMETER_SQUARED;
        private bool IsCarom => gameMode == GameMode.KoreanCarom || gameMode == GameMode.JapaneseCarom || gameMode == GameMode.ThreeCushionCarom;

        public static Vrcbce From(BilliardsTable t) => new Vrcbce
        {
            gameMode = (GameMode)Get<int>(t, "gameMode"),
            isOpen = Get<bool>(t, "isOpen"), isTeam2Turn = Get<bool>(t, "isTeam2Turn"), isTeam2Blue = Get<bool>(t, "isTeam2Blue"),
            isFoul = Get<bool>(t, "isFoul"), isGameInMenus = Get<bool>(t, "isGameInMenus"), isTeam2Winner = Get<bool>(t, "isTeam2Winner"),
            isGameOver = Get<bool>(t, "isGameOver"), isPlayerAllowedToPlay = Get<bool>(t, "isPlayerAllowedToPlay"), _isGameBreak = Get<bool>(t, "_isGameBreak"),
            isMadePoint = Get<bool>(t, "isMadePoint"), isMadeFoul = Get<bool>(t, "isMadeFoul"), fourBallCueLeftTable = Get<bool>(t, "fourBallCueLeftTable"),
            isSimulatedByUs = true,
            ballsArePocketed = (bool[])Get<bool[]>(t, "ballsArePocketed").Clone(), oldBallsArePocketed = (bool[])Get<bool[]>(t, "oldBallsArePocketed").Clone(),
            firstHitBallThisTurn = Get<int>(t, "firstHitBallThisTurn"), secondBallHitThisTurn = Get<int>(t, "secondBallHitThisTurn"),
            thirdBallHitThisTurn = Get<int>(t, "thirdBallHitThisTurn"), cushionsHitThisTurn = Get<int>(t, "cushionsHitThisTurn"),
            scores = (int[])Get<int[]>(t, "scores").Clone(), turnID = Get<uint>(t, "turnID"),
            currentBallPositions = (Vector3[])Get<Vector3[]>(t, "currentBallPositions").Clone(),
            scoreNeededToWinCarom = t.scoreNeededToWinCarom, SPOT_POSITION_X = t.SPOT_POSITION_X, SPOT_CAROM_X = t.SPOT_CAROM_X,
            BALL_DIAMETER_SQUARED = Get<float>(t, "BALL_DIAMETER_SQUARED"),
        };

        /// <summary>What differs between VRCBCE's result and the table's (empty when they agree).</summary>
        public string Diff(BilliardsTable t, bool hits = false)
        {
            var s = new StringBuilder();
            void B(string f, bool v) { if (Get<bool>(t, f) != v) s.Append(f).Append(" table ").Append(!v).Append(" vrcbce ").Append(v).Append("; "); }
            B("isGameInMenus", isGameInMenus);
            B("isGameOver", isGameOver);
            if (isGameOver) B("isTeam2Winner", isTeam2Winner);
            B("isFoul", isFoul);
            B("isTeam2Turn", isTeam2Turn);
            B("isOpen", isOpen);
            B("isTeam2Blue", isTeam2Blue);
            B("_isGameBreak", _isGameBreak);
            B("isPlayerAllowedToPlay", isPlayerAllowedToPlay);
            B("isMadePoint", isMadePoint);
            B("isMadeFoul", isMadeFoul);
            if (Get<uint>(t, "turnID") != turnID) s.Append("turnID ").Append(Get<uint>(t, "turnID")).Append(" vs ").Append(turnID).Append("; ");
            int[] ts = Get<int[]>(t, "scores");
            if (ts[0] != scores[0] || ts[1] != scores[1]) s.Append($"scores {ts[0]}:{ts[1]} vs {scores[0]}:{scores[1]}; ");
            if (Get<int>(t, "firstHitBallThisTurn") != firstHitBallThisTurn && hits) s.Append("firstHit; ");
            if (Get<int>(t, "secondBallHitThisTurn") != secondBallHitThisTurn && hits) s.Append("secondHit; ");
            if (Get<int>(t, "thirdBallHitThisTurn") != thirdBallHitThisTurn && hits) s.Append("thirdHit; ");
            if (IsCarom && !isGameInMenus)
            {
                Vector3[] p = Get<Vector3[]>(t, "currentBallPositions");
                if (p[0] != currentBallPositions[0] || p[9] != currentBallPositions[9]) s.Append($"cue balls {p[0]} {p[9]} vs {currentBallPositions[0]} {currentBallPositions[9]}; ");
            }
            return s.ToString();
        }

        private void RefreshNetworkData(bool newIsTeam2Playing) => isTeam2Turn = newIsTeam2Playing;
        private void ApplyTableColour(bool isTeam2Color) { }
        private void HandleFoulEffects() { }

        // PoolStateManager.Base.cs
        public void HandleEndOfTurn()
        {
            isSimulatedByUs = false;

            var isCorrectBallSunk = false;
            var isOpponentColourSunk = false;
            var winCondition = false;
            var foulCondition = ballsArePocketed[0];
            var deferLossCondition = false;
            var is8Sink = ballsArePocketed[1];
            var numberOfSunkBlues = 0;
            var numberOfSunkOranges = 0;

            switch (gameMode) {
                case GameMode.EightBall:
                    HandleEightBallEndOfTurn(
                        is8Sink,
                        out numberOfSunkBlues,
                        out numberOfSunkOranges,
                        ref isCorrectBallSunk,
                        ref isOpponentColourSunk,
                        ref foulCondition,
                        out deferLossCondition,
                        out winCondition
                    );

                    break;
                case GameMode.NineBall:
                    HandleNineBallEndOfTurn(ref foulCondition, ref isCorrectBallSunk, out winCondition);

                    break;
                case GameMode.KoreanCarom:
                case GameMode.JapaneseCarom:
                    HandleCaromEndOfTurn();

                    isCorrectBallSunk = isMadePoint;
                    isOpponentColourSunk = isMadeFoul;
                    winCondition = scores[Convert.ToInt32(isTeam2Turn)] >= scoreNeededToWinCarom;

                    break;
                case GameMode.ThreeCushionCarom:
                    HandleThreeCushionCaromEndOfTurn();

                    isCorrectBallSunk = isMadePoint;
                    winCondition = scores[Convert.ToInt32(isTeam2Turn)] >= scoreNeededToWinCarom;

                    break;
                default:
                    return;
            }

            if (winCondition)
            {
                if (foulCondition)
                    OnTurnOverGameWon(!isTeam2Turn, true);
                else
                    OnTurnOverGameWon(isTeam2Turn, false);

                return;
            }

            if (deferLossCondition)
            {
                OnTurnOverGameWon(!isTeam2Turn, true);

                return;
            }

            if (foulCondition)
            {
                OnTurnOverFoul();

                return;
            }

            if (isCorrectBallSunk && !isOpponentColourSunk)
            {
                if (gameMode == GameMode.EightBall && isOpen)
                {
                    if (numberOfSunkBlues != numberOfSunkOranges)
                    {
                        isTeam2Blue = numberOfSunkBlues > numberOfSunkOranges ? isTeam2Turn : !isTeam2Turn;

                        isOpen = false;
                        ApplyTableColour(isTeam2Turn);
                    }
                }

                isPlayerAllowedToPlay = true;
                _isGameBreak = false;

                RefreshNetworkData(isTeam2Turn);

                return;
            }

            isPlayerAllowedToPlay = true;
            _isGameBreak = false;

            if (IsCarom)
            {
                Vector3 temp = currentBallPositions[0];
                currentBallPositions[0] = currentBallPositions[9];
                currentBallPositions[9] = temp;
            }

            turnID++;

            RefreshNetworkData(!isTeam2Turn);
        }

        private void OnTurnOverGameWon(bool newIsTeam2Winner, bool causedByFoul)
        {
            isGameInMenus = true;

            isTeam2Winner = newIsTeam2Winner;
            isFoul = causedByFoul;
            isGameOver = true;

            RefreshNetworkData(isTeam2Turn);
        }

        private void OnTurnOverFoul()
        {
            isFoul = true;
            isPlayerAllowedToPlay = true;
            turnID++;

            RefreshNetworkData(!isTeam2Turn);
        }

        private int GetLowestNumberedBall(bool[] balls)
        {
            for (int i = 2; i < 9; i++)
            {
                if (!balls[i])
                    return i;
            }

            if (!balls[1])
                return 1;

            return !balls[9] ? 9 : 0;
        }

        public void HandleBallCollision(int ballID, int otherBallID)
        {
            if (ballID != 0)
                return;

            switch (gameMode) {
                case GameMode.EightBall:
                    if (firstHitBallThisTurn == 0) {
                        firstHitBallThisTurn = otherBallID;

                        if (IsFirstEightBallHitFoul(firstHitBallThisTurn, GetNumberOfSunkBlues(), GetNumberOfSunkOranges()))
                            HandleFoulEffects();
                    }

                    break;
                case GameMode.NineBall:
                    if (firstHitBallThisTurn == 0) {
                        firstHitBallThisTurn = otherBallID;
                    }

                    break;
                case GameMode.KoreanCarom:
                    HandleKorean4BallScoring(otherBallID);

                    break;
                case GameMode.JapaneseCarom:
                    HandleJapanese4BallScoring(otherBallID);

                    break;
                case GameMode.ThreeCushionCarom:
                    HandleThreeCushionCaromScoring(otherBallID);

                    break;
            }
        }

        // PoolStateManager.EightBall.cs
        private void HandleEightBallEndOfTurn(
            bool is8Sink,
            out int numberOfSunkBlues,
            out int numberOfSunkOranges,
            ref bool isCorrectBallSunk,
            ref bool isOpponentColourSunk,
            ref bool foulCondition,
            out bool deferLossCondition,
            out bool winCondition
        )
        {
            var isBlue = !isOpen && (isTeam2Turn && isTeam2Blue || !isTeam2Turn && !isTeam2Blue);

            numberOfSunkBlues = GetNumberOfSunkBlues();
            numberOfSunkOranges = GetNumberOfSunkOranges();
            var isWrongHit = IsFirstEightBallHitFoul(firstHitBallThisTurn, numberOfSunkBlues, numberOfSunkOranges);

            for (var i = 2; i < NUMBER_OF_SIMULATED_BALLS; i++)
            {
                if (ballsArePocketed[i] == oldBallsArePocketed[i])
                    continue;

                if (isOpen)
                    isCorrectBallSunk = true;
                else if (isBlue)
                {
                    if (i > 1 && i < 9)
                        isCorrectBallSunk = true;
                    else
                        isOpponentColourSunk = true;
                }
                else
                {
                    if (i >= 9)
                        isCorrectBallSunk = true;
                    else
                        isOpponentColourSunk = true;
                }
            }

            winCondition = isBlue ? numberOfSunkBlues == 7 && is8Sink : numberOfSunkOranges == 7 && is8Sink;

            if (isWrongHit)
            {
                foulCondition = true;
            }
            else if (firstHitBallThisTurn == 0)
            {
                foulCondition = true;
            }

            deferLossCondition = is8Sink;
        }

        private int GetNumberOfSunkOranges()
        {
            var num = 0;

            for (var i = 9; i < 16; i++)
            {
                if (ballsArePocketed[i])
                {
                    num++;
                }
            }

            return num;
        }

        private int GetNumberOfSunkBlues()
        {
            var num = 0;

            for (var i = 2; i < 9; i++)
            {
                if (ballsArePocketed[i])
                {
                    num++;
                }
            }

            return num;
        }

        private bool IsFirstEightBallHitFoul(int hitBallID, int numberOfSunkBlues, int numberOfSunkOranges)
        {
            if (isOpen)
                return hitBallID == 1;

            var isBlue = isTeam2Turn && isTeam2Blue || !isTeam2Turn && !isTeam2Blue;
            var winCondition = isBlue ? numberOfSunkBlues == 7 && ballsArePocketed[1] : numberOfSunkOranges == 7 && ballsArePocketed[1];

            if (winCondition)
                return hitBallID != 1;

            if (isBlue)
                return hitBallID < 2 || hitBallID > 8;

            return hitBallID < 9;
        }

        // PoolStateManager.NineBall.cs
        private void HandleNineBallEndOfTurn(ref bool foulCondition, ref bool isCorrectBallSunk, out bool winCondition)
        {
            foulCondition = foulCondition ||
                            GetLowestNumberedBall(oldBallsArePocketed) != firstHitBallThisTurn ||
                            firstHitBallThisTurn == 0;

            winCondition = ballsArePocketed[9];

            for (int i = 1; i < 10; i++)
            {
                if (ballsArePocketed[i] != oldBallsArePocketed[i])
                {
                    isCorrectBallSunk = true;
                }
            }
        }

        // PoolStateManager.Carom.cs
        private void HandleJapanese4BallScoring(int otherBallID)
        {
            if (firstHitBallThisTurn == 0)
                firstHitBallThisTurn = otherBallID;
            else if (secondBallHitThisTurn == 0)
            {
                if (otherBallID == firstHitBallThisTurn)
                    return;

                secondBallHitThisTurn = otherBallID;

                OnLocalCaromPoint(otherBallID);
            }
            else if (thirdBallHitThisTurn == 0)
            {
                if (otherBallID == firstHitBallThisTurn || otherBallID == secondBallHitThisTurn)
                {
                    return;
                }

                thirdBallHitThisTurn = otherBallID;

                OnLocalCaromPoint(otherBallID);
            }
        }

        private void HandleKorean4BallScoring(int otherBallID)
        {
            if (otherBallID == 9)
            {
                if (isMadeFoul)
                    return;

                isMadeFoul = true;
                scores[Convert.ToUInt32(isTeam2Turn)]--;

                if (scores[Convert.ToUInt32(isTeam2Turn)] < 0)
                    scores[Convert.ToUInt32(isTeam2Turn)] = 0;
            }
            else if (firstHitBallThisTurn == 0)
                firstHitBallThisTurn = otherBallID;
            else if (otherBallID != firstHitBallThisTurn)
            {
                if (secondBallHitThisTurn != 0)
                    return;

                secondBallHitThisTurn = otherBallID;
                OnLocalCaromPoint(otherBallID);
            }
        }

        private void OnLocalCaromPoint(int ball)
        {
            isMadePoint = true;

            scores[Convert.ToUInt32(isTeam2Turn)]++;

            if (scores[Convert.ToUInt32(isTeam2Turn)] > 10)
                scores[Convert.ToUInt32(isTeam2Turn)] = 10;
        }

        private Vector3 GetFourBallCueStartingPosition(bool team)
        {
            return team ? new Vector3(SPOT_CAROM_X, 0.0f, 0.0f) : new Vector3(-SPOT_CAROM_X, 0.0f, 0.0f);
        }

        private void HandleCaromEndOfTurn()
        {
            if (fourBallCueLeftTable)
            {
                currentBallPositions[0] = GetFourBallCueStartingPosition(isTeam2Turn);

                if (IsCueContacting())
                {
                    currentBallPositions[0] = GetFourBallCueStartingPosition(!isTeam2Turn);

                    if (IsCueContacting())
                    {
                        currentBallPositions[0] = Vector3.zero;

                        isFoul = true;
                    }
                }

                fourBallCueLeftTable = false;
            }
        }

        // PoolStateManager.ThreeCushionCarom.cs
        private void HandleThreeCushionCaromScoring(int otherBallID)
        {
            if (secondBallHitThisTurn != 0)
                return;

            if (firstHitBallThisTurn == 0)
            {
                firstHitBallThisTurn = otherBallID;

                return;
            }

            if (otherBallID == firstHitBallThisTurn)
                return;

            secondBallHitThisTurn = otherBallID;

            if (cushionsHitThisTurn < 3)
                return;

            if (_isGameBreak && firstHitBallThisTurn != 2)
                return;

            OnLocalCaromPoint(otherBallID);
        }

        private void HandleThreeCushionCaromEndOfTurn()
        {
            if (!fourBallCueLeftTable)
                return;

            currentBallPositions[0] = new Vector3(-SPOT_POSITION_X, 0.0f, 0.0f);

            if (IsThreeCushionCueBlockedByOtherCueBall())
            {
                currentBallPositions[0] = Vector3.zero;

                if (IsThreeCushionCueBlockedByObjectBall())
                {
                    currentBallPositions[0] = new Vector3(SPOT_POSITION_X, 0.0f, 0.0f);
                }
            } else if (IsThreeCushionCueBlockedByObjectBall())
            {
                currentBallPositions[0] = new Vector3(SPOT_POSITION_X, 0.0f, 0.0f);

                if (IsThreeCushionCueBlockedByOtherCueBall())
                {
                    currentBallPositions[0] = Vector3.zero;
                }
            }

            fourBallCueLeftTable = false;
        }

        private bool IsThreeCushionCueBlockedByObjectBall()
        {
            return (currentBallPositions[0] - currentBallPositions[2]).sqrMagnitude < BALL_DIAMETER_SQUARED;
        }

        private bool IsThreeCushionCueBlockedByOtherCueBall()
        {
            return (currentBallPositions[0] - currentBallPositions[9]).sqrMagnitude < BALL_DIAMETER_SQUARED;
        }

        // PoolStateManager.cs
        private bool IsCueContacting()
        {
            switch(gameMode) {
                case GameMode.EightBall:
                    for (int i = 1; i < NUMBER_OF_SIMULATED_BALLS; i++)
                    {
                        if (ballsArePocketed[i])
                            continue;

                        if ((currentBallPositions[0] - currentBallPositions[i]).sqrMagnitude < BALL_DIAMETER_SQUARED)
                            return true;
                    }

                    return false;
                case GameMode.NineBall:
                    for (int i = 1; i <= 9; i++)
                    {
                        if (ballsArePocketed[i])
                        {
                            continue;
                        }

                        if ((currentBallPositions[0] - currentBallPositions[i]).sqrMagnitude < BALL_DIAMETER_SQUARED)
                        {
                            return true;
                        }
                    }

                    return false;
                case GameMode.KoreanCarom:
                case GameMode.JapaneseCarom:
                    if ((currentBallPositions[0] - currentBallPositions[9]).sqrMagnitude < BALL_DIAMETER_SQUARED)
                        return true;

                    if ((currentBallPositions[0] - currentBallPositions[2]).sqrMagnitude < BALL_DIAMETER_SQUARED)
                        return true;

                    if ((currentBallPositions[0] - currentBallPositions[3]).sqrMagnitude < BALL_DIAMETER_SQUARED)
                        return true;

                    return false;
                case GameMode.ThreeCushionCarom:
                    if ((currentBallPositions[0] - currentBallPositions[9]).sqrMagnitude < BALL_DIAMETER_SQUARED)
                        return true;

                    if ((currentBallPositions[0] - currentBallPositions[2]).sqrMagnitude < BALL_DIAMETER_SQUARED)
                        return true;

                    return false;
            }

            return false;
        }
    }

    // ------------------------------------------------------------------ 8-ball regression (one table, practice)

    private static void Regression(BilliardsTable t)
    {
        Section("8-ball regression on " + t.name);
        t._UnlockTable();
        t._SignUpAsPlayer1();
        Send(t);
        Check("practice mode", Get<bool>(t, "isGameModePractice"));
        t._StartGame();
        Send(t);
        Check("game started", !Get<bool>(t, "isGameInMenus"));
        Check("break: ball in hand", Get<bool>(t, "isRepositioningCueBall") && t.marker.activeSelf);
        Check("break: behind the head string", Mathf.Approximately(MaxX(t), -t.SPOT_POSITION_X));

        // Break
        t._DebugPlaceCueBall();
        Send(t);
        Check("ball placed", !Get<bool>(t, "isRepositioningCueBall") && Get<bool>(t, "isPlayerAllowedToPlay"));
        Shoot(t, 0f, 9f);
        int steps = Settle(t);
        Send(t);
        Note($"break: {steps} steps, {PocketedCount(t)} pocketed, open {Get<bool>(t, "isOpen")}, foul {Get<bool>(t, "isFoul")}");
        Check("break ended the turn", !Get<bool>(t, "turnIsRunning") && !Get<bool>(t, "isGameInMenus") || Get<bool>(t, "isGameOver"));
        CheckAtRest(t);

        // Scratch: the cue ball into the far right corner pocket.
        PrepareTurn(t);
        Layout(t);
        PlaceCue(t, new Vector3(0.95f, 0f, 0.5f));
        bool team2Before = Get<bool>(t, "isTeam2Turn");
        Shoot(t, 45f, 2f);
        Settle(t);
        Send(t);
        Check("scratch: foul", Get<bool>(t, "isFoul"));
        Check("scratch: turn changed", Get<bool>(t, "isTeam2Turn") != team2Before);
        Check("scratch: ball in hand anywhere", Get<bool>(t, "isRepositioningCueBall") && t.marker.activeSelf &&
                                                Mathf.Approximately(MaxX(t), t.tableWidth));
        Check("scratch: cue ball back on the table", !Get<bool[]>(t, "ballsArePocketed")[0]);

        // Early 8: sink the black before the group is cleared.
        PrepareTurn(t);
        Layout(t);
        Vector3[] pos = Get<Vector3[]>(t, "currentBallPositions");
        Get<bool[]>(t, "ballsArePocketed")[1] = false;
        pos[1] = new Vector3(0.95f, 0f, 0.5f);
        PlaceCue(t, new Vector3(0.95f - 0.177f, 0f, 0.5f - 0.177f));
        bool shooterTeam2 = Get<bool>(t, "isTeam2Turn");
        Shoot(t, 45f, 2.5f);
        Settle(t);
        Send(t);
        Check("early 8: black pocketed", Get<bool[]>(t, "ballsArePocketed")[1]);
        Check("early 8: game over", Get<bool>(t, "isGameInMenus") && Get<bool>(t, "isGameOver") && !Get<bool>(t, "gameWasReset"));
        Check("early 8: the other team wins", Get<bool>(t, "isTeam2Winner") == !shooterTeam2);
        Check("game over: player ids cleared in the snapshot", Synced<int[]>(t, "syncPlayerIDs")[0] == 0);

        // Win: team 1 has cleared the blues and pots the black.
        t._SignUpAsPlayer1();
        t._StartGame();
        Send(t);
        t._DebugPlaceCueBall();
        Send(t);
        Set(t, "isTeam2Turn", false);
        Set(t, "isOpen", false);
        Set(t, "isTeam2Blue", false);
        Set(t, "_isGameBreak", false);
        bool[] pocketed = Get<bool[]>(t, "ballsArePocketed");
        for (int i = 2; i <= 8; i++) pocketed[i] = true;
        CopyOld(t);
        Layout(t);
        pos = Get<Vector3[]>(t, "currentBallPositions");
        pocketed[1] = false;
        pos[1] = new Vector3(0.95f, 0f, 0.5f);
        PlaceCue(t, new Vector3(0.95f - 0.177f, 0f, 0.5f - 0.177f));
        Shoot(t, 45f, 2.5f);
        Settle(t);
        Send(t);
        Check("win: game over", Get<bool>(t, "isGameInMenus") && Get<bool>(t, "isGameOver"));
        Check("win: team 1 wins", !Get<bool>(t, "isTeam2Winner") && !Get<bool>(t, "isFoul"));

        // Reset mid-game.
        t._SignUpAsPlayer1();
        t._StartGame();
        Send(t);
        t._EndGame();
        Send(t);
        Check("reset: back in the menus", Get<bool>(t, "isGameInMenus") && Get<bool>(t, "gameWasReset"));
        Check("reset: reason instance owner", Get<int>(t, "latestResetReason") == 0);
    }

    // ------------------------------------------------------------------ networking (tables as clients)

    private static void SyncTests(BilliardsTable a, BilliardsTable b)
    {
        Section("menu changes both ways");
        a._UnlockTable();
        Send(a);
        Transfer(a, b);
        Check("B sees the table unlocked", !Get<bool>(b, "isTableLocked"));
        b._Select9Ball();
        Send(b);
        Transfer(b, a);
        Check("A sees B's mode", Get<int>(a, "gameMode") == 1);
        for (int i = 0; i < 13; i++) a._IncreaseTimer();
        Send(a);
        Check("timer clamp is in A's snapshot", Synced<int>(a, "syncTimer") == 60);
        Transfer(a, b);
        Check("B's timer is 60", Get<int>(b, "timerSecondsPerShot") == 60);
        for (int i = 0; i < 12; i++) b._DecreaseTimer();
        Send(b);
        Transfer(b, a);
        b._Select8Ball();
        Send(b);
        Transfer(b, a);
        Check("A back to 8-ball, no timer", Get<int>(a, "gameMode") == 0 && Get<int>(a, "timerSecondsPerShot") == 0);

        Section("repeated snapshot is ignored");
        uint seq = Get<uint>(a, "lastAppliedSeq");
        Transfer(b, a); // same (seq, writer) again
        Check("seq unchanged", Get<uint>(a, "lastAppliedSeq") == seq);

        Section("simultaneous sign-up (both write the same seq)");
        uint before = Synced<uint>(a, "syncSeq");
        a._SignUpAsPlayer1();
        b._SignUpAsPlayer2();
        Send(a);
        Send(b);
        Check("both wrote seq N+1", Synced<uint>(a, "syncSeq") == before + 1 && Synced<uint>(b, "syncSeq") == before + 1);
        // B's ownership request wins: its words reach A. A must apply them although the seq matches its own.
        Transfer(b, a);
        Check("A applied B's snapshot", Get<int>(a, "player2ID") == 2 && Get<int>(a, "player1ID") == 0);
        Check("A's local slot follows the synced ids", Get<int>(a, "localPlayerID") == -1);
        // A signs up again (as it would after seeing its sign-up lost).
        a._SignUpAsPlayer1();
        Send(a);
        Transfer(a, b);
        Check("B sees both players", Get<int>(b, "player1ID") == 1 && Get<int>(b, "player2ID") == 2);
        Check("B's local slot", Get<int>(b, "localPlayerID") == 1 && Get<int>(a, "localPlayerID") == 0);

        Section("game start and a shot, two clients");
        a._StartGame();
        Send(a);
        Transfer(a, b);
        Check("B in game", !Get<bool>(b, "isGameInMenus") && Get<uint>(b, "gameID") == Get<uint>(a, "gameID"));
        Check("A breaks, B watches", IsLocalTurn(a) && !IsLocalTurn(b));
        Check("cue access by team: A team 1's cue, B team 2's", a.IsCueAccessAllowed(0) && !a.IsCueAccessAllowed(1) && !b.IsCueAccessAllowed(0) && b.IsCueAccessAllowed(1));
        Check("ball in hand (marker, desktop placing) only for the breaker", a.IsLocalBallInHand && !b.IsLocalBallInHand);
        Note("rack max diff A/B after B's own Initialize8Ball (VRCBCE re-jitters per client): " + MaxDiff(a, b).ToString("G3"));
        a._DebugPlaceCueBall();
        Send(a);
        Transfer(a, b);
        Shoot(a, 0f, 9f);
        // the strike snapshot is written at strike time
        Check("strike snapshot sent at once", Synced<uint>(a, "syncSeq") == Get<uint>(a, "lastAppliedSeq") && (Synced<uint>(a, "syncFlags") & 1u) != 0);
        Transfer(a, b);
        Check("B holds the snapshot while simulating", Get<bool>(b, "isUpdateLocked") && Get<bool>(b, "turnIsRunning"));
        Check("B's start state equals A's strike state", MaxDiff(a, b) == 0f);
        Check("B's full start state (y, velocities, spins) equals A's: " + FullDiff(a, b), FullDiff(a, b) == "");

        // Late joiner D joins mid-shot (strike snapshot).
        BilliardsTable d = Table(LateJoiners[1]);
        LateJoin(d, 4);
        Transfer(a, d);
        Check("D (mid-shot) set up at once", Get<bool>(d, "hasRunSyncOnce") && !Get<bool>(d, "isUpdateLocked") && Get<bool>(d, "turnIsRunning"));
        Check("D (not playing) may hold no cue", !d.IsCueAccessAllowed(0) && !d.IsCueAccessAllowed(1));

        int stepsA = Settle(a);
        int stepsB = Settle(b);
        int stepsD = Settle(d);
        Check($"same steps A {stepsA} B {stepsB} D {stepsD}", stepsA == stepsB && stepsA == stepsD);
        // A ran the rules inside its last step (a scratch puts its cue ball back), so compare the object balls with A
        // and everything between the two watchers.
        Check("B's object balls bit-identical to A's after the shot", ObjectBallsSame(a, b));
        Check("D's object balls bit-identical to A's after the shot", ObjectBallsSame(a, d));
        Check("B and D bit-identical after the shot " + FullDiff(b, d), FullDiff(b, d) == "" && SamePocketed(b, d));
        Check("only the shooter ran the rules", Get<bool>(a, "isSerializeRequested") && !Get<bool>(b, "isSerializeRequested") && !Get<bool>(d, "isSerializeRequested"));
        Send(a);
        Transfer(a, b);
        Transfer(a, d);
        Check("B after the end-of-turn snapshot", MaxDiff(a, b) == 0f && Get<bool>(b, "isTeam2Turn") == Get<bool>(a, "isTeam2Turn"));
        Check("D after the end-of-turn snapshot", MaxDiff(a, d) == 0f && Get<bool>(d, "isTeam2Turn") == Get<bool>(a, "isTeam2Turn"));

        Section("late join mid-game (at rest)");
        BilliardsTable c = Table(LateJoiners[0]);
        LateJoin(c, 3);
        Transfer(a, c);
        Check("C keeps the snapshot's balls (no fresh rack)", MaxDiff(a, c) == 0f && SamePocketed(a, c));
        Check("C in game, same turn", !Get<bool>(c, "isGameInMenus") && Get<bool>(c, "isTeam2Turn") == Get<bool>(a, "isTeam2Turn"));
        Check("C's ball texture is the 8-ball set", c.ballRenderers[2].material.GetTexture(c.uniformBallTexture) == c.sets[0]);
        Check("C has all 16 balls active", c.ballTransforms[15].gameObject.activeSelf);
        Check("C is a spectator", Get<int>(c, "localPlayerID") == -1 && !IsLocalTurn(c));

        Section("timer expiry");
        BilliardsTable shooter = IsLocalTurn(a) ? a : b;
        BilliardsTable other = shooter == a ? b : a;
        // The preview's GetOwner(grip) is always player 1, so the watcher, as player 2, isn't the grip owner and only
        // stops; the shooter runs as player 1 for this one call, as the player holding the cue would.
        foreach (BilliardsTable t in new[] { other, shooter })
        {
            Set(t, "timerSecondsPerShot", 10);
            Set(t, "isTimerRunning", true);
            Set(t, "remainingTime", -0.01f);
        }
        int otherId = Get<int>(other, "networkingLocalPlayerID");
        SetPlayer(other, 2);
        Invoke(other, "HandleTimerCountdown");
        SetPlayer(other, otherId);
        Check("the watcher (not the grip owner) only stops playing", !Get<bool>(other, "isPlayerAllowedToPlay") && !Get<bool>(other, "isSerializeRequested"));
        bool turnBefore = Get<bool>(shooter, "isTeam2Turn");
        int shooterId = Get<int>(shooter, "networkingLocalPlayerID");
        SetPlayer(shooter, 1);
        Invoke(shooter, "HandleTimerCountdown");
        SetPlayer(shooter, shooterId);
        Send(shooter);
        Check("time out is a foul and changes the turn", Get<bool>(shooter, "isFoul") && Get<bool>(shooter, "isTeam2Turn") != turnBefore);
        Transfer(shooter, other);
        Transfer(shooter, c);
        Check("the other player now has ball in hand", IsLocalTurn(other) && Get<bool>(other, "isRepositioningCueBall"));

        Section("a foreign snapshot during our own shot");
        BilliardsTable now = IsLocalTurn(a) ? a : b;
        BilliardsTable watcher = now == a ? b : a;
        now._DebugPlaceCueBall();
        Send(now);
        Transfer(now, watcher);
        Shoot(now, 180f, 3f);
        Check("shooter simulates", Get<bool>(now, "isSimulatedByUs"));
        watcher._EndGame(); // the other player resets the table mid-shot
        Send(watcher);
        Transfer(watcher, now);
        Check("shooter stops simulating as the shooter", !Get<bool>(now, "isSimulatedByUs") && Get<bool>(now, "isGameInMenus"));

        Section("player leaves mid-game (owner leaves mid-shot)");
        a._SignUpAsPlayer1();
        Send(a);
        Transfer(a, b);
        b._SignUpAsPlayer2();
        Send(b);
        Transfer(b, a);
        a._StartGame();
        Send(a);
        Transfer(a, b);
        a._DebugPlaceCueBall();
        Send(a);
        Transfer(a, b);
        Shoot(a, 0f, 9f);
        Transfer(a, b); // B simulates A's shot; A (the owner) leaves now
        Invoke(b, "OnPlayerLeft", PlayerFor(b, 1));
        Send(b);
        Check("B (master) reset the table", Get<bool>(b, "isGameInMenus") && Get<bool>(b, "gameWasReset") && Get<int>(b, "latestResetReason") == 3);
        Check("B's reset snapshot clears the ids", Synced<int[]>(b, "syncPlayerIDs")[1] == 0);
        Settle(b);

        Section("player leaves in the menus");
        b._SignUpAsPlayer2();
        Send(b);
        Set(b, "player1ID", 1);
        Invoke(b, "OnPlayerLeft", PlayerFor(b, 1));
        Send(b);
        Check("the leaver's slot is cleared (VRCBCE never matched it)", Get<int>(b, "player1ID") == 0 && Get<int>(b, "player2ID") == 2);

        Section("game over, then late join");
        BilliardsTable e = Table(LateJoiners[2]);
        LateJoin(e, 5);
        Transfer(b, e);
        Check("E is in the menus", Get<bool>(e, "isGameInMenus") && Get<int>(e, "player2ID") == 2 && Get<int>(e, "player1ID") == 0);
        Check("no cue access after the game", !b.IsCueAccessAllowed(0) && !b.IsCueAccessAllowed(1) && !e.IsCueAccessAllowed(0) && !e.IsCueAccessAllowed(1));
        Check("E's menu shows the main menu", e.poolMenu.mainMenu == null || e.poolMenu.mainMenu.activeSelf);
    }

    // ------------------------------------------------------------------ M5 review: ball in hand, the marker, the grips

    private static void ReviewTests(BilliardsTable a, BilliardsTable b)
    {
        Section("ball in hand on a watcher: B follows the marker, clamps from synced state");
        // The menus check the preview's one real player id (A's harness id), so B signs up first.
        b._SignUpAsPlayer2();
        Send(b);
        Transfer(b, a);
        a._SignUpAsPlayer1();
        Send(a);
        Transfer(a, b);
        Check("two players, no practice", Get<int>(b, "player1ID") == 1 && Get<int>(b, "player2ID") == 2 && !Get<bool>(a, "isGameModePractice"));
        a._StartGame();
        Send(a);
        Transfer(a, b);
        Check("A has ball in hand on the break; B sees it but doesn't have it",
            a.IsLocalBallInHand && !b.IsLocalBallInHand && Get<bool>(b, "isRepositioningCueBall") && b.marker.activeSelf);
        Check("the kitchen limit is the same on both (B had the whole table before)",
            Mathf.Approximately(MaxX(a), -a.SPOT_POSITION_X) && Mathf.Approximately(MaxX(b), -b.SPOT_POSITION_X));
        // A's marker, synced to B, is past the head string: B's ball follows it, clamped like A's.
        Transform bm = b.marker.transform;
        bm.position = b.tableSurface.TransformPoint(new Vector3(0.3f, 0f, 0.25f));
        Vector3 bMarkerBefore = bm.position;
        Invoke(b, "HandleRepositioningCueBall");
        Check("B's cue ball follows the synced marker, clamped to the kitchen",
            Approx(Balls(b)[0], new Vector3(-b.SPOT_POSITION_X, 0f, 0.25f)));
        Check("B doesn't write the marker", bm.position == bMarkerBefore);

        Section("B2: a forced marker drop on a client without ball in hand");
        uint seqB = Synced<uint>(b, "syncSeq");
        b.marker.GetComponent<BilliardsMarker>().OnDrop();
        Check("B writes no snapshot and doesn't take the table", !Get<bool>(b, "isSerializeRequested") && Synced<uint>(b, "syncSeq") == seqB);
        Check("A's ball in hand stays on B", Get<bool>(b, "isRepositioningCueBall") && b.marker.activeSelf);

        Section("B1: held marker on a moved, rotated table (the hand unparents it)");
        Transform root = a.transform;
        root.GetPositionAndRotation(out Vector3 rootPos, out Quaternion rootRot);
        root.SetPositionAndRotation(new Vector3(3.7f, 0.4f, -6.2f), Quaternion.Euler(0f, 123f, 0f));
        Transform am = a.marker.transform;
        Transform home = am.parent;
        var fakeMarker = new FakePickup { held = true, player = StageTime.SDK.Networking.LocalPlayer };
        a.markerPickup.Backend = fakeMarker;
        am.SetParent(null, true);
        Vector3 target = new Vector3(-0.8f, 0f, 0.2f);
        am.position = a.tableSurface.TransformPoint(target) + a.tableSurface.up * 0.03f; // held a little above the cloth
        Vector3 heldAt = am.position;
        Invoke(a, "HandleRepositioningCueBall");
        Check("the cue ball goes under the held marker (table space): " + Balls(a)[0].ToString("F4"), Approx(Balls(a)[0], target));
        Check("a held marker isn't written", am.position == heldAt);
        am.position = a.tableSurface.TransformPoint(new Vector3(0.4f, 0f, -0.1f));
        Invoke(a, "HandleRepositioningCueBall");
        Check("held past the head string: clamped to the kitchen", Approx(Balls(a)[0], new Vector3(-a.SPOT_POSITION_X, 0f, -0.1f)));
        fakeMarker.held = false;
        am.SetParent(home, true);
        Invoke(a, "HandleRepositioningCueBall");
        Check("let go: the marker sits on the ball", (am.position - a.tableSurface.TransformPoint(Balls(a)[0])).magnitude < 1e-4f);

        Section("B2: the ball in hand passes on while A holds the marker (forced drop)");
        fakeMarker.held = true;
        Invoke(a, "OnTurnOverFoul"); // the shot clock ran out: B's ball in hand. The table hides A's marker (a drop).
        Send(a);
        uint seqA = Synced<uint>(a, "syncSeq");
        fakeMarker.held = false;
        fakeMarker.dropReason = StageTime.SDK.STPickupDropReason.Disabled; // the table made it unpickupable
        a.marker.GetComponent<BilliardsMarker>().OnDrop();
        Check("A writes nothing more and keeps the table as it was", !Get<bool>(a, "isSerializeRequested") && Synced<uint>(a, "syncSeq") == seqA);
        Check("B's ball in hand stays (foul, B's turn)", Get<bool>(a, "isRepositioningCueBall") && Get<bool>(a, "isFoul") && Get<bool>(a, "isTeam2Turn"));
        Check("A's marker isn't A's any more", !a.markerPickup.pickupable);
        Transfer(a, b);
        Check("B has ball in hand anywhere", b.IsLocalBallInHand && Mathf.Approximately(MaxX(b), b.tableWidth));
        var fakeMarkerB = new FakePickup { player = StageTime.SDK.Networking.LocalPlayer, dropReason = StageTime.SDK.STPickupDropReason.Forced };
        b.markerPickup.Backend = fakeMarkerB;
        b.marker.GetComponent<BilliardsMarker>().OnDrop();
        Check("a forced drop of B's own marker doesn't place the ball", Get<bool>(b, "isRepositioningCueBall") && !Get<bool>(b, "isSerializeRequested"));
        // An interactor-side cancel (desktop: the menu opened; VR: tracking lost) drops with Disabled while the marker
        // is still on and pickupable: no placement, and the marker stays on the ball for B to grab again.
        fakeMarkerB.dropReason = StageTime.SDK.STPickupDropReason.Disabled;
        b.marker.GetComponent<BilliardsMarker>().OnDrop();
        Invoke(b, "HandleRepositioningCueBall");
        Check("an interactor-side cancel (Disabled) doesn't place the ball; the marker stays on it, pickupable",
            Get<bool>(b, "isRepositioningCueBall") && !Get<bool>(b, "isSerializeRequested") && b.marker.activeSelf && b.markerPickup.pickupable &&
            b.IsLocalBallInHand && (b.marker.transform.position - b.tableSurface.TransformPoint(Balls(b)[0])).magnitude < 1e-4f);
        fakeMarkerB.dropReason = StageTime.SDK.STPickupDropReason.Player;
        b.marker.GetComponent<BilliardsMarker>().OnDrop();
        b.markerPickup.Backend = null;
        Check("B places it by letting go of the marker", !Get<bool>(b, "isRepositioningCueBall"));
        Send(b);
        Transfer(b, a);
        Check("A sees it placed", !Get<bool>(a, "isRepositioningCueBall") && Balls(a)[0] == Balls(b)[0]);
        a.markerPickup.Backend = null;
        root.SetPositionAndRotation(rootPos, rootRot);

        Section("H1: the other-hand lock needs a holder");
        BilliardsCue cue = Cue(a, 0);
        BilliardsCueOffhand off = cue.otherHand;
        var fakeOff = new FakePickup { held = true, player = StageTime.SDK.Networking.LocalPlayer };
        off.pickup.Backend = fakeOff;
        Vector3 offLocal = off.transform.localPosition;
        off.OnPickup();
        off.OnPickupUseDown();
        Vector3 lockAt = off.transform.position;
        off.transform.position += Vector3.up * 0.2f;
        Check("locked while held", (off.TargetPosition - lockAt).magnitude < 1e-4f);
        fakeOff.held = false; // the holder left: StageTime reports nobody holding it
        Check("a lock without a holder is ignored", off.TargetPosition == off.transform.position);
        fakeOff.held = true;
        cue.OnPickup(); // the main grip's new holder
        Check("taking the main grip clears the lock", !GetF<bool>(off, "isLocked") && off.TargetPosition == off.transform.position);
        cue.OnDrop();
        off.OnPickupUseDown();
        off.OnOwnershipTransferred(StageTime.SDK.Networking.LocalPlayer); // ownership arrives after the press
        Check("a holder's own lock survives its ownership arriving", GetF<bool>(off, "isLocked"));
        off.OnDrop();
        SetF(off, "isLocked", true); // left behind by a holder who left
        off.OnOwnershipTransferred(StageTime.SDK.Networking.LocalPlayer); // the master reclaims the grip
        Check("a reclaimed grip's lock is cleared", !GetF<bool>(off, "isLocked"));
        off.pickup.Backend = null;
        off.transform.localPosition = offLocal;

        Section("H2: a respawn isn't lost when the grips' owner left");
        StageTime.SDK.Internal.ISdkRuntime real = StageTime.SDK.Internal.SdkRuntime.Current;
        RuntimeProxy proxy = RuntimeProxy.Wrap(real);
        try
        {
            StageTime.SDK.StageTimePlayer leaver = PlayerFor(a, 9);
            proxy.owners[cue.gameObject] = leaver;
            proxy.owners[cue.otherPickup.gameObject] = leaver;
            proxy.master = true;
            StageTime.SDK.Internal.SdkRuntime.Current = proxy.AsRuntime;
            SetF(cue, "respawnPending", true);
            Invoke(cue, "TryRespawn");
            Check("the master takes both grips and keeps the respawn pending",
                GetF<bool>(cue, "respawnPending") && proxy.setOwnerCalls.Contains(cue.gameObject) && proxy.setOwnerCalls.Contains(cue.otherPickup.gameObject));
            proxy.owners[cue.gameObject] = StageTime.SDK.Networking.LocalPlayer;
            cue.OnOwnershipTransferred(StageTime.SDK.Networking.LocalPlayer);
            Check("still pending until both grips arrive", GetF<bool>(cue, "respawnPending"));
            proxy.owners[cue.otherPickup.gameObject] = StageTime.SDK.Networking.LocalPlayer;
            cue.OnOwnershipTransferred(StageTime.SDK.Networking.LocalPlayer);
            Check("respawned once the ownership arrived", !GetF<bool>(cue, "respawnPending"));

            proxy.owners[cue.gameObject] = leaver;
            proxy.owners[cue.otherPickup.gameObject] = leaver;
            proxy.master = false;
            proxy.setOwnerCalls.Clear();
            SetF(cue, "respawnPending", true);
            Invoke(cue, "TryRespawn");
            Check("a non-master leaves it to the master", !GetF<bool>(cue, "respawnPending") && proxy.setOwnerCalls.Count == 0);

            StageTime.SDK.StageTimePlayer other = PresentPlayer(2);
            proxy.owners[cue.gameObject] = other;
            proxy.owners[cue.otherPickup.gameObject] = other;
            proxy.master = true;
            SetF(cue, "respawnPending", true);
            Invoke(cue, "TryRespawn");
            Check("a present owner respawns it on their device", !GetF<bool>(cue, "respawnPending") && proxy.setOwnerCalls.Count == 0);
        }
        finally
        {
            StageTime.SDK.Internal.SdkRuntime.Current = real;
        }
    }

    // ------------------------------------------------------------------ two-client test bugs: reset, late join

    private static void ResetTests(BilliardsTable a, BilliardsTable b)
    {
        Section("reset on team 2's turn (VRCBCE ran it as a turn change)");
        b._SignUpAsPlayer2();
        Send(b);
        Transfer(b, a);
        a._SignUpAsPlayer1();
        Send(a);
        Transfer(a, b);
        a._StartGame();
        Send(a);
        Transfer(a, b);
        Invoke(a, "OnTurnOverFoul"); // team 2's turn
        Send(a);
        Transfer(a, b);
        Check("team 2's turn on both", Get<bool>(a, "isTeam2Turn") && Get<bool>(b, "isTeam2Turn") && IsLocalTurn(b));
        int serialA = a.CueState >> BilliardsTable.CueStateSerialShift;
        int serialB = b.CueState >> BilliardsTable.CueStateSerialShift;
        b._EndGame(); // B, on turn, presses Reset
        Send(b);
        Transfer(b, a);
        foreach (BilliardsTable t in new[] { b, a })
        {
            Check(t.name + ": players cleared", Get<int>(t, "player1ID") == 0 && Get<int>(t, "player2ID") == 0 && Get<int>(t, "localPlayerID") == -1);
            Check(t.name + ": reset message shown", t.poolMenu.winnerText.text.Contains("reset") && t.poolMenu.mainMenu.activeSelf);
            Check(t.name + ": no cue access", !t.IsCueAccessAllowed(0) && !t.IsCueAccessAllowed(1));
            Check(t.name + ": the cues respawn", (t.CueState >> BilliardsTable.CueStateSerialShift) != (t == a ? serialA : serialB));
        }

        Section("game over, then late join (the last game's table and menu)");
        Fresh(a);
        Fresh(b);
        b._SignUpAsPlayer2();
        Send(b);
        Transfer(b, a);
        a._SignUpAsPlayer1();
        Send(a);
        Transfer(a, b);
        a._StartGame();
        Send(a);
        Transfer(a, b);
        a._DebugPlaceCueBall();
        Send(a);
        Transfer(a, b);
        Shoot(a, 0f, 9f);
        Transfer(a, b);
        Settle(a);
        Settle(b);
        Send(a);
        Transfer(a, b);
        if (!Get<bool>(b, "isGameInMenus")) b._EndGame();
        Send(b);
        Transfer(b, a);
        Check("the game is over (in the menus, a game played)", Get<bool>(b, "isGameInMenus") && Get<uint>(b, "gameID") > 0);
        BilliardsTable f = Table(LateJoiners[3]);
        LateJoin(f, 6);
        Transfer(b, f);
        bool[] pocketed = Get<bool[]>(f, "ballsArePocketed");
        Vector3[] balls = Balls(f);
        bool placed = true;
        float rackOffset = 0f;
        for (int i = 1; i < 16; i++)
        {
            if (pocketed[i]) continue;
            placed &= (f.ballTransforms[i].localPosition - balls[i]).magnitude < 1e-4f;
            rackOffset = Mathf.Max(rackOffset, (f.ballTransforms[i].localPosition - Balls(b)[i]).magnitude);
        }
        Check("F's balls are where the last game left them (max offset " + rackOffset.ToString("G3") + ")", placed && rackOffset < 1e-4f && SamePocketed(b, f));
        Check("F keeps the synced players and has no cue", Get<int>(f, "player1ID") == Get<int>(b, "player1ID") && !f.IsCueAccessAllowed(0) && !f.IsCueAccessAllowed(1));
        Check("F shows the main menu and the result", f.poolMenu.mainMenu.activeSelf && f.poolMenu.winnerText.text != "");
        // The join-time calls into the menu can be dropped (TODO(SDK)): the first Update shows the state again.
        string result = f.poolMenu.winnerText.text;
        f.poolMenu.mainMenu.SetActive(false);
        f.poolMenu.winnerText.text = "";
        Check("a menu push is pending after the first snapshot", Get<bool>(f, "isMenuRepushPending"));
        Invoke(f, "Update");
        Check("the first Update pushes the menu again", f.poolMenu.mainMenu.activeSelf && f.poolMenu.winnerText.text == result && !Get<bool>(f, "isMenuRepushPending"));
    }

    /// <summary>The preview has no pickups: this stands in for StageTime's pickup runtime.</summary>
    public sealed class FakePickup : StageTime.SDK.Internal.IPickupBackend
    {
        public bool held;
        public StageTime.SDK.StageTimePlayer player;
        public StageTime.SDK.STPickupHand hand = StageTime.SDK.STPickupHand.Right;
        public StageTime.SDK.STPickupDropReason dropReason;
        public Transform home;
        public bool IsHeld => held;
        public StageTime.SDK.StageTimePlayer CurrentPlayer => held ? player : null;
        public StageTime.SDK.STPickupHand CurrentHand => held ? hand : StageTime.SDK.STPickupHand.None;
        public StageTime.SDK.STPickupDropReason LastDropReason => dropReason;
        public Transform HomeParent => home;
        public void Drop() { held = false; dropReason = StageTime.SDK.STPickupDropReason.Forced; }
        public void HandOver(StageTime.SDK.STPickup other) { }
        public void PickUp(StageTime.SDK.STInputHand pickUpHand) { }
    }

    /// <summary>
    /// The preview's runtime with ownership, the master and player validity overridden (the preview's single player
    /// owns everything and is always the master).
    /// </summary>
    public class RuntimeProxy : System.Reflection.DispatchProxy
    {
        public StageTime.SDK.Internal.ISdkRuntime inner;
        public readonly Dictionary<GameObject, StageTime.SDK.StageTimePlayer> owners = new Dictionary<GameObject, StageTime.SDK.StageTimePlayer>();
        public readonly List<GameObject> setOwnerCalls = new List<GameObject>();
        public bool? master;
        public StageTime.SDK.STInputMethod? inputMethod;
        public StageTime.SDK.Internal.ISdkRuntime AsRuntime => (StageTime.SDK.Internal.ISdkRuntime)(object)this;

        public static RuntimeProxy Wrap(StageTime.SDK.Internal.ISdkRuntime inner)
        {
            object p = Create<StageTime.SDK.Internal.ISdkRuntime, RuntimeProxy>();
            var proxy = (RuntimeProxy)p;
            proxy.inner = inner;
            return proxy;
        }

        protected override object Invoke(MethodInfo m, object[] args)
        {
            switch (m.Name)
            {
                case "GetOwner":
                    if (owners.TryGetValue((GameObject)args[0], out StageTime.SDK.StageTimePlayer o)) return o;
                    break;
                case "IsOwner":
                    if (owners.TryGetValue((GameObject)args[1], out StageTime.SDK.StageTimePlayer q))
                        return q != null && args[0] != null && q.playerId == ((StageTime.SDK.StageTimePlayer)args[0]).playerId;
                    break;
                case "SetOwner":
                    setOwnerCalls.Add((GameObject)args[1]);
                    break;
                case "get_IsMaster":
                    if (master.HasValue) return master.Value;
                    break;
                case "get_InputMethod":
                    if (inputMethod.HasValue) return inputMethod.Value;
                    break;
            }
            return m.Invoke(inner, args);
        }
    }

    /// <summary>A player who is in the room (the preview knows only its own player).</summary>
    private static StageTime.SDK.StageTimePlayer PresentPlayer(int id)
    {
        StageTime.SDK.StageTimePlayer local = StageTime.SDK.Networking.LocalPlayer;
        var backend = (StageTime.SDK.Internal.IPlayerBackend)typeof(StageTime.SDK.StageTimePlayer).GetField("backend", Flags).GetValue(local);
        object p = System.Reflection.DispatchProxy.Create<StageTime.SDK.Internal.IPlayerBackend, PlayerProxy>();
        ((PlayerProxy)p).inner = backend;
        return StageTime.SDK.StageTimePlayer.Create((StageTime.SDK.Internal.IPlayerBackend)p, id);
    }

    /// <summary>The preview's player queries, with every player valid.</summary>
    public class PlayerProxy : System.Reflection.DispatchProxy
    {
        public StageTime.SDK.Internal.IPlayerBackend inner;

        protected override object Invoke(MethodInfo m, object[] args) => m.Name == "IsValid" ? true : m.Invoke(inner, args);
    }

    private static bool Approx(Vector3 x, Vector3 y) => (x - y).magnitude < 1e-4f;
    private static Vector3[] Balls(BilliardsTable t) => Get<Vector3[]>(t, "currentBallPositions");
    private static float MaxX(BilliardsTable t) => (float)typeof(BilliardsTable).GetProperty("BallInHandMaxX", Flags).GetValue(t);
    private static BilliardsCue Cue(BilliardsTable t, int team) =>
        t.transform.Find("Core Table Code/Team " + (team + 1) + " Main Grip").GetComponent<BilliardsCue>();
    private static T GetF<T>(object o, string field) => (T)o.GetType().GetField(field, Flags).GetValue(o);
    private static void SetF(object o, string field, object value) => o.GetType().GetField(field, Flags).SetValue(o, value);
    private static object Invoke(object o, string method, params object[] args) => o.GetType().GetMethod(method, Flags).Invoke(o, args);

    // ------------------------------------------------------------------ helpers

    private static void LateJoin(BilliardsTable t, int playerId)
    {
        if (!Get<bool>(t, "hasRunSyncOnce") && Get<uint>(t, "lastAppliedSeq") <= 1)
        {
            // A non-owner never writes in Start; the preview's single player owns everything, so undo its write.
            Set(t, "lastAppliedSeq", 0u);
            Set(t, "lastAppliedWriter", 0);
        }
        SetPlayer(t, playerId);
        Check(t.name + " starts unsynced", !Get<bool>(t, "hasRunSyncOnce"));
    }

    /// <summary>Back to an unlocked table in the menus with nobody signed up.</summary>
    private static void Fresh(BilliardsTable t)
    {
        Settle(t);
        if (!Get<bool>(t, "isGameInMenus")) t._EndGame();
        Send(t);
        for (int i = 1; i <= 4; i++) Set(t, "player" + i + "ID", 0);
        t._UnlockTable();
        Send(t);
    }

    private static void SetPlayer(BilliardsTable t, int id) => Set(t, "networkingLocalPlayerID", id);

    /// <summary>A player handle for <paramref name="id"/> on the preview's backend (that player isn't in the room).</summary>
    private static StageTime.SDK.StageTimePlayer PlayerFor(BilliardsTable t, int id)
    {
        StageTime.SDK.StageTimePlayer local = StageTime.SDK.Networking.LocalPlayer;
        var backend = (StageTime.SDK.Internal.IPlayerBackend)typeof(StageTime.SDK.StageTimePlayer).GetField("backend", Flags).GetValue(local);
        return StageTime.SDK.StageTimePlayer.Create(backend, id);
    }

    private static bool IsLocalTurn(BilliardsTable t) => (bool)Invoke(t, "IsLocalTurn");

    private static void PrepareTurn(BilliardsTable t)
    {
        if (Get<bool>(t, "isRepositioningCueBall")) { t._DebugPlaceCueBall(); Send(t); }
    }

    /// <summary>Lines the object balls still on the table up along the left short rail, out of the way.</summary>
    private static void Layout(BilliardsTable t)
    {
        Vector3[] pos = Get<Vector3[]>(t, "currentBallPositions");
        bool[] pocketed = Get<bool[]>(t, "ballsArePocketed");
        for (int i = 1, k = 0; i < 16; i++)
        {
            if (pocketed[i]) continue;
            pos[i] = new Vector3(-1.0f, 0f, -0.5f + 0.07f * k++);
        }
    }

    private static void PlaceCue(BilliardsTable t, Vector3 p)
    {
        Get<Vector3[]>(t, "currentBallPositions")[0] = p;
        Get<bool[]>(t, "ballsArePocketed")[0] = false;
        Set(t, "isCueOutOfBounds", false);
    }

    private static void CopyOld(BilliardsTable t) => Invoke(t, "CopyGameStateToOldState");

    private static void Shoot(BilliardsTable t, float angle, float speed)
    {
        t.debugShotAngle = angle;
        t.debugShotElevation = 0f;
        t.debugShotSpeed = speed;
        t.debugShotSpin = Vector2.zero;
        t._DebugShoot();
        if (!Get<bool>(t, "turnIsRunning")) Fail(t.name + ": the debug shot did not start a turn");
    }

    private static int Settle(BilliardsTable t)
    {
        int steps = 0;
        while (Get<bool>(t, "turnIsRunning") && steps < 40000)
        {
            Invoke(t, "AdvancePhysicsStep");
            steps++;
        }
        if (Get<bool>(t, "turnIsRunning")) Fail(t.name + ": did not settle");
        return steps;
    }

    /// <summary>Runs the table's LateUpdate, which writes a requested snapshot.</summary>
    private static void Send(BilliardsTable t) => Invoke(t, "LateUpdate");

    /// <summary>The network: the receiver's synced fields take the sender's words, then OnDeserialization.</summary>
    private static void Transfer(BilliardsTable from, BilliardsTable to)
    {
        foreach (FieldInfo f in SyncedFields())
        {
            object value = f.GetValue(from);
            if (value is Array array) value = array.Clone();
            f.SetValue(to, value);
        }
        to.OnDeserialization();
    }

    private static List<FieldInfo> syncedFields;

    private static List<FieldInfo> SyncedFields()
    {
        if (syncedFields != null) return syncedFields;
        syncedFields = new List<FieldInfo>();
        foreach (FieldInfo f in typeof(BilliardsTable).GetFields(Flags))
        {
            foreach (object attribute in f.GetCustomAttributes(true))
            {
                if (attribute.GetType().Name == "SyncedAttribute") syncedFields.Add(f);
            }
        }
        return syncedFields;
    }

    private static void CheckAtRest(BilliardsTable t)
    {
        Vector3[] v = Get<Vector3[]>(t, "currentBallVelocities");
        bool[] pocketed = Get<bool[]>(t, "ballsArePocketed");
        for (int i = 1; i < 16; i++)
        {
            if (!pocketed[i] && v[i] != Vector3.zero) { Fail("ball " + i + " moves after the turn"); return; }
        }
    }

    private static float MaxDiff(BilliardsTable a, BilliardsTable b)
    {
        Vector3[] pa = Get<Vector3[]>(a, "currentBallPositions");
        Vector3[] pb = Get<Vector3[]>(b, "currentBallPositions");
        bool[] pocketed = Get<bool[]>(a, "ballsArePocketed");
        float max = 0f;
        for (int i = 0; i < 16; i++)
        {
            if (pocketed[i]) continue;
            max = Mathf.Max(max, Mathf.Abs(pa[i].x - pb[i].x), Mathf.Abs(pa[i].z - pb[i].z));
        }
        return max;
    }

    /// <summary>Every simulated value that differs between two tables (empty when none does).</summary>
    private static string FullDiff(BilliardsTable a, BilliardsTable b)
    {
        var s = new StringBuilder();
        foreach (string field in new[] { "currentBallPositions", "currentBallVelocities", "currentAngularVelocities" })
        {
            Vector3[] x = Get<Vector3[]>(a, field);
            Vector3[] y = Get<Vector3[]>(b, field);
            bool[] pocketed = Get<bool[]>(a, "ballsArePocketed");
            for (int i = 0; i < 16; i++)
            {
                if (!pocketed[i] && x[i] != y[i]) s.Append(field).Append('[').Append(i).Append("] ").Append(x[i].ToString("G9")).Append(" vs ").Append(y[i].ToString("G9")).Append("; ");
            }
        }
        foreach (string field in new[] { "isCueOutOfBounds", "fourBallCueLeftTable", "_preventEndOfTurn" })
        {
            if (Get<bool>(a, field) != Get<bool>(b, field)) s.Append(field).Append("; ");
        }
        return s.ToString();
    }

    private static bool ObjectBallsSame(BilliardsTable a, BilliardsTable b)
    {
        Vector3[] pa = Get<Vector3[]>(a, "currentBallPositions");
        Vector3[] pb = Get<Vector3[]>(b, "currentBallPositions");
        bool[] ka = Get<bool[]>(a, "ballsArePocketed");
        bool[] kb = Get<bool[]>(b, "ballsArePocketed");
        for (int i = 1; i < 16; i++)
        {
            if (ka[i] != kb[i] || (!ka[i] && pa[i] != pb[i])) return false;
        }
        return true;
    }

    private static bool SamePocketed(BilliardsTable a, BilliardsTable b)
    {
        bool[] x = Get<bool[]>(a, "ballsArePocketed");
        bool[] y = Get<bool[]>(b, "ballsArePocketed");
        for (int i = 0; i < 16; i++) if (x[i] != y[i]) return false;
        return true;
    }

    private static int PocketedCount(BilliardsTable t)
    {
        int n = 0;
        foreach (bool p in Get<bool[]>(t, "ballsArePocketed")) if (p) n++;
        return n;
    }

    private static BilliardsTable Table(string name)
    {
        GameObject go = GameObject.Find(name);
        if (go == null) throw new InvalidOperationException("no " + name + " (run Spawn first, in Play Mode)");
        return go.GetComponent<BilliardsTable>();
    }

    private static T Get<T>(BilliardsTable t, string field) => (T)Field(field).GetValue(t);
    private static T Synced<T>(BilliardsTable t, string field) => Get<T>(t, field);
    private static void Set(BilliardsTable t, string field, object value) => Field(field).SetValue(t, value);

    private static FieldInfo Field(string name)
    {
        FieldInfo f = typeof(BilliardsTable).GetField(name, Flags);
        if (f == null) throw new MissingFieldException(nameof(BilliardsTable), name);
        return f;
    }

    private static object Invoke(BilliardsTable t, string method, params object[] args)
    {
        MethodInfo m = typeof(BilliardsTable).GetMethod(method, Flags);
        if (m == null) throw new MissingMethodException(nameof(BilliardsTable), method);
        return m.Invoke(t, args);
    }

    private static void Section(string title) => log.Append("== ").AppendLine(title);
    private static void Note(string message) => log.Append("   ").AppendLine(message);

    private static void Check(string what, bool ok)
    {
        checks++;
        if (!ok) failures++;
        log.Append(ok ? "   ok   " : "   FAIL ").AppendLine(what);
    }

    private static void Fail(string message)
    {
        failures++;
        log.Append("   FAIL ").AppendLine(message);
    }
}
