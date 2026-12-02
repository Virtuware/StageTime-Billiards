// M7 performance harness: per-frame script cost of 1, 2, 4 or 8 tables in Assets/Scenes/BilliardsPerf.unity (eight
// BilliardsTable prefabs in a grid; the first N are active).
//
// Editor-only and outside the compiled package (Tools~ is ignored by Unity). The local preview runs the scripts as
// Mono C#, not Wasm, so the times here are Editor Mono times: use them to compare scenarios and table counts. Gas per
// event (the runtime's 200,000 cap) is measured outside Unity by running the stc-compiled Wasm in WACS (see
// Documentation~/porting-notes.md, "M7: performance").
//
// Open Assets/Scenes/BilliardsPerf.unity, enter Play Mode, then (two calls: the frame time changes between them):
//   unity command script run --project-path <project> --file Packages/com.stagetime.billiards/Tools~/BilliardsPerfHarness.cs --entry BilliardsPerfHarness.Prepare
//   unity command script run --project-path <project> --file Packages/com.stagetime.billiards/Tools~/BilliardsPerfHarness.cs --entry BilliardsPerfHarness.Run
// Run measures, for 1, 2, 4 and 8 active tables: idle (tables locked in their menus, as after loading), in-game idle
// (a practice 8-ball game, cue ball placed, balls at rest, nobody holding a cue) and mid-break (every active table
// breaks at once, 10 m/s from the head spot, until all balls stop), at 72 fps (deltaTime 1/72 s), plus one hitch frame
// (the accumulator at the desktop cap, 0.1 s: 8 physics steps) right after a break. Prepare fixes deltaTime at 1/72 s
// (Time.captureDeltaTime); Run puts it back. Each frame calls Update on every table,
// menu and desktop view, then LateUpdate on every table and cue, in Unity's order, synchronously; physics steps per
// frame are read from the table's accumulator.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using UnityEngine;

public static class BilliardsPerfHarness
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const float FrameTime = 1f / 72f;
    private const int IdleFrames = 600;

    private sealed class Rig
    {
        public BilliardsTable Table;
        public Action TableUpdate, TableLateUpdate, MenuUpdate, ViewUpdate, Cue1LateUpdate, Cue2LateUpdate;
        public double TableTicks, MenuTicks, ViewTicks, CueTicks;
        public int Steps, MaxSteps;
    }

    private struct Result
    {
        public string Name;
        public int Tables, Frames;
        public double TableUs, MenuUs, ViewUs, CueUs; // per table per frame (mean)
        public double MaxFrameUs;                      // all tables, worst frame
        public double AllocPerFrame;                   // bytes, all tables
        public double StepsPerFrame;                   // per table (mean over frames with a running turn)
        public int MaxSteps;
    }

    public static string Prepare()
    {
        Time.captureDeltaTime = FrameTime;
        return "deltaTime fixed at 1/72 s from the next frame";
    }

    public static string Run()
    {
        if (Mathf.Abs(Time.deltaTime - FrameTime) > 1e-6f) return "Run Prepare first (deltaTime is " + Time.deltaTime + ")";
        var sb = new StringBuilder();
        var results = new List<Result>();
        Transform root = GameObject.Find("BilliardsPerf/Tables")?.transform;
        if (root == null) return "Open Assets/Scenes/BilliardsPerf.unity and enter Play Mode first.";

        var all = new List<BilliardsTable>();
        foreach (Transform t in root) all.Add(t.GetComponent<BilliardsTable>());
        // Warm up every code path once on every table (JIT), then measure.
        foreach (int n in new[] { 8, 1, 2, 4, 8 })
        {
            List<Rig> rigs = Activate(all, n);
            bool warm = results.Count == 0 && n == 8 && sb.Length == 0;
            foreach (Rig r in rigs) ToMenus(r.Table, true);
            Result idle = Measure(rigs, "idle", IdleFrames, FrameTime, false, false);
            foreach (Rig r in rigs) StartPractice(r.Table);
            Result inGame = Measure(rigs, "in-game idle", IdleFrames, FrameTime, false, false);
            foreach (Rig r in rigs) Break(r.Table);
            Result brk = Measure(rigs, "mid-break", 4000, FrameTime, true, false);
            foreach (Rig r in rigs) Break(r.Table);
            Result hitch = Measure(rigs, "hitch frame (8 steps)", 1, FrameTime, false, true);
            foreach (Rig r in rigs) Settle(r.Table);
            foreach (Rig r in rigs) ToMenus(r.Table, true);
            if (warm) { sb.Append("warm-up done\n"); continue; }
            results.Add(idle);
            results.Add(inGame);
            results.Add(brk);
            results.Add(hitch);
        }
        Activate(all, 8);
        Time.captureDeltaTime = 0f;

        sb.Append("| Scenario | Tables | Frames | Table us | Menu us | View us | Cues us | Per table us | All tables us (mean) | Worst frame us | Steps/frame | Max steps | GC B/frame |\n");
        sb.Append("|---|---|---|---|---|---|---|---|---|---|---|---|---|\n");
        foreach (Result r in results)
        {
            double perTable = r.TableUs + r.MenuUs + r.ViewUs + r.CueUs;
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                "| {0} | {1} | {2} | {3:F1} | {4:F1} | {5:F1} | {6:F1} | {7:F1} | {8:F1} | {9:F1} | {10:F2} | {11} | {12:F0} |\n",
                r.Name, r.Tables, r.Frames, r.TableUs, r.MenuUs, r.ViewUs, r.CueUs, perTable, perTable * r.Tables, r.MaxFrameUs,
                r.StepsPerFrame, r.MaxSteps, r.AllocPerFrame);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Tables share nothing: each has its own camera, HUD, cues, menu and synced arrays, and a break on one leaves the
    /// others' balls, scores and state untouched.
    /// </summary>
    public static string Independence()
    {
        Transform root = GameObject.Find("BilliardsPerf/Tables")?.transform;
        if (root == null) return "Open Assets/Scenes/BilliardsPerf.unity and enter Play Mode first.";
        var all = new List<BilliardsTable>();
        foreach (Transform t in root) all.Add(t.GetComponent<BilliardsTable>());
        List<Rig> rigs = Activate(all, all.Count);
        foreach (Rig r in rigs) { Settle(r.Table); StartPractice(r.Table); }

        var sb = new StringBuilder();
        int failures = 0;
        void Check(string what, bool ok) { if (!ok) { failures++; sb.Append("FAIL ").Append(what).Append('\n'); } }

        var seen = new HashSet<object>();
        foreach (BilliardsTable t in all)
        {
            var view = t.GetComponentInChildren<BilliardsDesktopView>(true);
            Check(t.name + ": own camera", seen.Add(view.cam));
            Check(t.name + ": own HUD", seen.Add(view.hud));
            Check(t.name + ": own menu", seen.Add(t.poolMenu));
            foreach (BilliardsCue c in t.GetComponentsInChildren<BilliardsCue>(true)) Check(t.name + ": own cue", seen.Add(c) && c.table == t);
            foreach (string f in new[] { "syncPositions", "syncScores", "syncPlayerIDs", "currentBallPositions", "ballsArePocketed" })
                Check(t.name + ": own " + f, seen.Add(Field(f).GetValue(t)));
        }

        void Frame()
        {
            foreach (Rig r in rigs) { r.TableUpdate(); r.MenuUpdate(); r.ViewUpdate(); }
            foreach (Rig r in rigs) { r.TableLateUpdate(); r.Cue1LateUpdate(); r.Cue2LateUpdate(); }
        }
        Frame(); // every table writes its new rack to the ball transforms
        var before = new List<string>();
        foreach (BilliardsTable t in all) before.Add(StateKey(t));
        Break(all[0]);
        for (int f = 0; f < 4000 && Get<bool>(all[0], "turnIsRunning"); f++) Frame();
        Frame();
        Check(all[0].name + ": its balls moved", StateKey(all[0]) != before[0]);
        for (int i = 1; i < all.Count; i++) Check(all[i].name + ": untouched by table 1's break", StateKey(all[i]) == before[i]);
        foreach (Rig r in rigs) ToMenus(r.Table, true);
        return sb.Append(all.Count).Append(" tables, ").Append(failures).Append(" failures").ToString();
    }

    private static string StateKey(BilliardsTable t)
    {
        var sb = new StringBuilder();
        foreach (Vector3 p in Get<Vector3[]>(t, "currentBallPositions")) sb.Append(p.x.ToString("R")).Append(',').Append(p.z.ToString("R")).Append(';');
        foreach (bool b in Get<bool[]>(t, "ballsArePocketed")) sb.Append(b ? '1' : '0');
        sb.Append(Get<uint>(t, "syncSeq")).Append(Get<uint>(t, "turnID")).Append(Get<bool>(t, "isTeam2Turn"));
        foreach (Transform b in t.ballTransforms) sb.Append(b.position.ToString("F5"));
        return sb.ToString();
    }

    private static List<Rig> Activate(List<BilliardsTable> all, int n)
    {
        var rigs = new List<Rig>();
        for (int i = 0; i < all.Count; i++)
        {
            all[i].gameObject.SetActive(i < n);
            if (i >= n) continue;
            BilliardsTable t = all[i];
            BilliardsCue[] cues = t.GetComponentsInChildren<BilliardsCue>(true);
            BilliardsDesktopView view = t.GetComponentInChildren<BilliardsDesktopView>(true);
            rigs.Add(new Rig
            {
                Table = t,
                TableUpdate = Bind(t, "Update"),
                TableLateUpdate = Bind(t, "LateUpdate"),
                MenuUpdate = Bind(t.poolMenu, "Update"),
                ViewUpdate = Bind(view, "Update"),
                Cue1LateUpdate = Bind(cues[0], "LateUpdate"),
                Cue2LateUpdate = Bind(cues[1], "LateUpdate"),
            });
        }
        return rigs;
    }

    private static Action Bind(object target, string method) =>
        (Action)Delegate.CreateDelegate(typeof(Action), target, target.GetType().GetMethod(method, Flags));

    /// <summary>Runs frames until <paramref name="untilSettled"/> tables stop (or <paramref name="frames"/>).</summary>
    /// <param name="hitch">Fill the accumulator to the cap first (a long frame: the most steps a frame runs).</param>
    private static Result Measure(List<Rig> rigs, string name, int frames, float dt, bool untilSettled, bool hitch)
    {
        float deltaTime = Time.deltaTime; // constant during this synchronous call (Prepare set it)
        foreach (Rig r in rigs) { r.TableTicks = r.MenuTicks = r.ViewTicks = r.CueTicks = 0; r.Steps = r.MaxSteps = 0; }
        // Unity's per-frame allocation counter keeps counting inside this synchronous call (GC.GetAllocatedBytes* reads 0
        // under Unity's Mono).
        using var allocs = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame");
        var sw = new Stopwatch();
        var frameSw = new Stopwatch();
        long maxFrameTicks = 0, allocTotal = 0;
        int runningFrames = 0, ran = 0;
        var accBefore = new float[rigs.Count];
        var running = new bool[rigs.Count];
        for (int f = 0; f < frames; f++)
        {
            if (untilSettled)
            {
                bool any = false;
                foreach (Rig r in rigs) any |= Get<bool>(r.Table, "turnIsRunning");
                if (!any) break;
            }
            for (int i = 0; i < rigs.Count; i++)
            {
                if (hitch) Set(rigs[i].Table, "accumulatedTime", Get<float>(rigs[i].Table, "MAX_SIMULATION_TIME_PER_FRAME"));
                accBefore[i] = Get<float>(rigs[i].Table, "accumulatedTime");
                running[i] = Get<bool>(rigs[i].Table, "turnIsRunning");
            }

            long alloc0 = allocs.CurrentValue;
            frameSw.Restart();
            foreach (Rig r in rigs)
            {
                sw.Restart(); r.TableUpdate(); sw.Stop(); r.TableTicks += sw.ElapsedTicks;
                sw.Restart(); r.MenuUpdate(); sw.Stop(); r.MenuTicks += sw.ElapsedTicks;
                sw.Restart(); r.ViewUpdate(); sw.Stop(); r.ViewTicks += sw.ElapsedTicks;
            }
            foreach (Rig r in rigs)
            {
                sw.Restart(); r.TableLateUpdate(); sw.Stop(); r.TableTicks += sw.ElapsedTicks;
                sw.Restart(); r.Cue1LateUpdate(); r.Cue2LateUpdate(); sw.Stop(); r.CueTicks += sw.ElapsedTicks;
            }
            frameSw.Stop();
            allocTotal += allocs.CurrentValue - alloc0;
            if (frameSw.ElapsedTicks > maxFrameTicks) maxFrameTicks = frameSw.ElapsedTicks;
            ran++;

            bool anyRan = false;
            for (int i = 0; i < rigs.Count; i++)
            {
                if (!running[i]) continue;
                anyRan = true;
                BilliardsTable t = rigs[i].Table;
                float cap = Get<float>(t, "MAX_SIMULATION_TIME_PER_FRAME");
                float acc = Mathf.Min(accBefore[i] + deltaTime, cap);
                float after = Get<float>(t, "accumulatedTime");
                int steps = Mathf.RoundToInt((acc - after) / t.TIME_PER_STEP);
                if (!Get<bool>(t, "turnIsRunning")) steps = Mathf.Max(steps, 1); // the step that settled it
                rigs[i].Steps += steps;
                if (steps > rigs[i].MaxSteps) rigs[i].MaxSteps = steps;
            }
            if (anyRan) runningFrames++;
        }

        double usPerTick = 1e6 / Stopwatch.Frequency;
        double denom = Math.Max(1, ran) * rigs.Count;
        var res = new Result { Name = name, Tables = rigs.Count, Frames = ran, MaxFrameUs = maxFrameTicks * usPerTick, AllocPerFrame = (double)allocTotal / Math.Max(1, ran) };
        int stepsTotal = 0;
        foreach (Rig r in rigs)
        {
            res.TableUs += r.TableTicks * usPerTick / denom;
            res.MenuUs += r.MenuTicks * usPerTick / denom;
            res.ViewUs += r.ViewTicks * usPerTick / denom;
            res.CueUs += r.CueTicks * usPerTick / denom;
            stepsTotal += r.Steps;
            if (r.MaxSteps > res.MaxSteps) res.MaxSteps = r.MaxSteps;
        }
        res.StepsPerFrame = runningFrames == 0 ? 0 : (double)stepsTotal / (runningFrames * rigs.Count);
        return res;
    }

    // ---- scenarios (the same calls as BilliardsSyncHarness)

    private static void ToMenus(BilliardsTable t, bool locked)
    {
        Settle(t);
        if (!Get<bool>(t, "isGameInMenus")) { t._EndGame(); Send(t); }
        for (int i = 1; i <= 4; i++) Set(t, "player" + i + "ID", 0);
        if (locked && !Get<bool>(t, "isTableLocked")) { t._LockTable(); Send(t); }
    }

    private static void StartPractice(BilliardsTable t)
    {
        if (Get<bool>(t, "isTableLocked")) t._UnlockTable();
        t._Select8Ball();
        Send(t);
        t._SignUpAsPlayer1();
        Send(t);
        t._StartGame();
        Send(t);
        Set(t, "introAnimTimer", 0f);
        if (Get<bool>(t, "isRepositioningCueBall")) { t._DebugPlaceCueBall(); Send(t); }
    }

    private static void Break(BilliardsTable t)
    {
        if (Get<bool>(t, "isGameInMenus")) StartPractice(t);
        Settle(t);
        // A fresh rack every time (the break is the worst case: 16 balls moving).
        t._EndGame(); Send(t);
        for (int i = 1; i <= 4; i++) Set(t, "player" + i + "ID", 0);
        StartPractice(t);
        t.debugCuePlacement = new Vector3(-0.5334f, 0f, 0f);
        t.debugShotAngle = 0f;
        t.debugShotElevation = 0f;
        t.debugShotSpeed = 10f;
        t.debugShotSpin = Vector2.zero;
        t._DebugShoot();
        Send(t);
    }

    private static void Settle(BilliardsTable t)
    {
        int n = 0;
        while (Get<bool>(t, "turnIsRunning") && n++ < 40000)
        {
            Invoke(t, "AdvancePhysicsStep");
            if (Get<bool>(t, "_preventEndOfTurn")) t._AllowEndOfTurn();
        }
        Send(t);
    }

    private static void Send(BilliardsTable t) => Invoke(t, "LateUpdate");

    private static readonly Dictionary<string, FieldInfo> fields = new Dictionary<string, FieldInfo>();

    private static FieldInfo Field(string name)
    {
        if (!fields.TryGetValue(name, out FieldInfo f))
        {
            f = typeof(BilliardsTable).GetField(name, Flags) ?? throw new MissingFieldException(nameof(BilliardsTable), name);
            fields[name] = f;
        }
        return f;
    }

    private static T Get<T>(BilliardsTable t, string field) => (T)Field(field).GetValue(t);
    private static void Set(BilliardsTable t, string field, object value) => Field(field).SetValue(t, value);
    private static object Invoke(BilliardsTable t, string method, params object[] args) => typeof(BilliardsTable).GetMethod(method, Flags).Invoke(t, args);
}
