// Wires the billiards scripts into Prefabs/BilliardsTable.prefab: adds BilliardsTable, BilliardsMenu and
// BilliardsPlayerSensor, the cues, the ball-in-hand marker, the cue ball's bonk and the desktop view (camera and
// HUD), sets their references and Inspector values (Documentation~/porting-notes.md), and points every
// menu button at the table. Rerunnable: it replaces what an earlier run added.
//
// Editor-only and outside the compiled package (Tools~ is ignored by Unity). Run it in the open Editor with the Unity
// CLI's Pipeline package:
//   unity command script run --project-path <project> --file Packages/com.stagetime.billiards/Tools~/BilliardsPrefabWiring.cs --entry BilliardsPrefabWiring.Run
using System.Collections.Generic;
using System.Text;
using StageTime.SDK;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public static class BilliardsPrefabWiring
{
    private const string PackageRoot = "Packages/com.stagetime.billiards/";
    private const string PrefabPath = PackageRoot + "Prefabs/BilliardsTable.prefab";
    private const string Art = PackageRoot + "Art/";
    private const string MenuPath = "VRCBCE Menu (M.O.O.N)";

    private static readonly string[] BallNames =
    {
        "Cue Ball", "Black Ball", "ball01", "ball02", "ball03", "ball04", "ball05", "ball06", "ball07",
        "ball09", "ball10", "ball11", "ball12", "ball13", "ball14", "ball15",
    };

    private static readonly string[] ShadowNames =
    {
        "Cue Ball Shadow", "Black Ball Shadow", "Ball 1 Shadow", "Ball 2 Shadow", "Ball 3 Shadow", "Ball 4 Shadow",
        "Ball 5 Shadow", "Ball 6 Shadow", "Ball 7 Shadow", "Ball 9 Shadow", "Ball 10 Shadow", "Ball 11 Shadow",
        "Ball 12 Shadow", "Ball 13 Shadow", "Ball 14 Shadow", "Ball 15 Shadow",
    };

    private static StringBuilder log;
    private static int problems;

    public static string Run()
    {
        log = new StringBuilder();
        problems = 0;
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            BilliardsTable table = Replace<BilliardsTable>(root);
            GameObject menuObject = Find(root.transform, MenuPath).gameObject;
            BilliardsMenu menu = Replace<BilliardsMenu>(menuObject);
            BilliardsPlayerSensor sensor = Replace<BilliardsPlayerSensor>(Find(root.transform, "LocalPlayerSensor").gameObject);
            sensor.table = table;

            WireTable(root.transform, table, menu);
            WireCues(root.transform, table, menu);
            WireMenu(menuObject.transform, menu);
            WireButtons(root.transform, menuObject.transform, table);

            EditorUtility.SetDirty(root);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            log.Insert(0, $"saved {PrefabPath}; {problems} problems\n");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        return log.ToString();
    }

    // ------------------------------------------------------------------ table

    private static void WireTable(Transform root, BilliardsTable t, BilliardsMenu menu)
    {
        Transform core = Find(root, "Core Table Code");
        t.poolMenu = menu;

        t.tableWidth = 1.1f;
        t.tableHeight = 0.64f;
        t.cornerPocket = new Vector3(1.135f, 0f, 0.685f);
        t.middlePocket = new Vector3(0f, 0f, 0.72f);
        t.pocketOuterRadius = 0.11f;
        t.pocketInnerRadius = 0.078f;
        t.ballDiameter = 0.06f;
        t.SPOT_POSITION_X = 0.5334f;
        t.SPOT_CAROM_X = 0.8001f;
        t.BALL_PL_X = 0.03f;
        t.BALL_PL_Y = 0.051961523f;
        t.TIME_PER_STEP = 0.0125f;
        t.EARTH_GRAVITY = 9.80665f;
        t.MASS_OF_BALL = 0.165f;
        t.CONTACT_POINT = new Vector3(0f, -0.03f, 0f);
        t.fakeBallShadows = true;
        t.tableModelHasRails = false;
        t.introAnimationLength = 2f;
        t.scoreNeededToWinCarom = 10;
        t.desktopAngleIncrement = 15f;

        t.tableBlue = new Color(0f, 0.5f, 1.5f, 1f);
        t.tableOrange = new Color(1.5f, 0.5f, 0f, 1f);
        t.tableRed = new Color(2.4f, 0f, 0f, 1f);
        t.tableWhite = new Color(2f, 2f, 2f, 1f);
        t.tableBlack = new Color(0.01f, 0.01f, 0.01f, 1f);
        t.tableYellow = new Color(1.498f, 0.753f, 0f, 1f);
        t.tableLightBlue = new Color(0.447f, 0.902f, 1.498f, 1f);
        t.markerOK = new Color(0f, 1f, 0f, 1f);
        t.markerNotOK = new Color(1f, 0f, 0f, 1f);
        t.gripColourActive = new Color(0f, 0.5f, 1.1f, 1f);
        t.gripColourInactive = new Color(0.34f, 0.34f, 0.34f, 1f);
        t.fabricGray = new Color(0.3f, 0.3f, 0.3f, 1f);
        t.fabricBlue = new Color(0.1f, 0.6f, 1f, 1f);
        t.fabricGreen = new Color(0.15f, 0.75f, 0.3f, 1f);
        t.uniformTableColour = "_EmissionColor";
        t.uniformCueColour = "_EmissionColor";
        t.uniformMarkerColour = "_Color";
        t.uniformBallTexture = "_BaseMap";

        Transform surface = Find(core, "Table Surface");
        t.tableSurface = surface;
        t.ballTransforms = new Transform[BallNames.Length];
        t.ballRenderers = new MeshRenderer[BallNames.Length];
        t.ballShadows = new Transform[ShadowNames.Length];
        Transform shadows = Find(core, "Shadows");
        for (int i = 0; i < BallNames.Length; i++)
        {
            t.ballTransforms[i] = Find(surface, BallNames[i]);
            t.ballRenderers[i] = t.ballTransforms[i] != null ? t.ballTransforms[i].GetComponent<MeshRenderer>() : null;
            t.ballShadows[i] = Find(shadows, ShadowNames[i]);
        }
        t.shadows = shadows.gameObject;
        t.sunkBallsPositionRoot = Find(core, "SunkBallBasePosition");
        t.plusOneParticleSystem = Find(core, "Plus").GetComponent<ParticleSystem>();
        t.minusOneParticleSystem = Find(core, "Minus").GetComponent<ParticleSystem>();
        t.guideline = Find(core, "guide/Guideline").gameObject;
        t.devhit = Find(core, "dev-hit").gameObject;
        t.marker = Find(core, "marker").gameObject;
        t.marker9ball = Find(core, "9ball_target").gameObject;
        t.pocketBlockers = Find(root, "Table Mesh/4ball_fillers").gameObject;
        t.tableRenderer = Find(root, "Table Mesh/table").GetComponent<MeshRenderer>();
        t.sets = new Texture[]
        {
            Load<Texture>(Art + "Textures/Balls-BlueOrange.png"),
            Load<Texture>(Art + "Textures/Balls-PinkGreen.png"),
            Load<Texture>(Art + "Textures/Balls-4Ball.png"),
            Load<Texture>(Art + "Textures/Balls-Multi.png"),
        };
        t.cueballMeshes = new[] { LoadMesh(Art + "Models/balls_all.fbx", "Ball_00"), LoadMesh(Art + "Models/balls_all.fbx", "Ball_00_1") };
        t.nineBall = LoadMesh(Art + "Models/balls_all.fbx", "Ball_9");

        t.playerTotems = new[] { Find(core, "Team 1 Main Grip").gameObject, Find(core, "Team 2 Main Grip").gameObject };
        t.cueTips = new[]
        {
            Find(core, "Team 1 Cue Parent/Team 1 Cue Mesh/Team 1 Cue Tip").gameObject,
            Find(core, "Team 2 Cue Parent/Team 2 Cue Mesh/Team 2 Cue Tip").gameObject,
        };
        t.cueRenderObjs = new[]
        {
            Find(core, "Team 1 Cue Parent/Team 1 Cue Mesh").GetComponent<MeshRenderer>(),
            Find(core, "Team 2 Cue Parent/Team 2 Cue Mesh").GetComponent<MeshRenderer>(),
        };
        // [team 1 main, team 2 main, team 1 offhand, team 2 offhand]: BilliardsTable colours grip i by team i % 2.
        t.cueGrips = new[]
        {
            Find(core, "Team 1 Main Grip").GetComponent<MeshRenderer>(),
            Find(core, "Team 2 Main Grip").GetComponent<MeshRenderer>(),
            Find(core, "Team 1 Main Grip/Team 1 Offhand Grip").GetComponent<MeshRenderer>(),
            Find(core, "Team 2 Main Grip/Team 2 Offhand Grip").GetComponent<MeshRenderer>(),
        };
        foreach (MeshRenderer grip in t.cueGrips)
            log.Append("grip ").Append(grip.name).Append(": ").AppendLine(grip.sharedMaterial != null ? grip.sharedMaterial.name : "(none)");
        t.desktopCueParents = new[] { Find(core, "Team 1 Cue Parent").gameObject, Find(core, "Team 2 Cue Parent").gameObject };

        t.audioSourcePoolContainer = Find(core, "AudioPool").gameObject;
        t.cueTipSrc = Find(core, "CueHitSource").GetComponent<AudioSource>();
        t.introSfx = Load<AudioClip>(Art + "Sounds/intro.wav");
        t.sinkSfx = Load<AudioClip>(Art + "Sounds/sink_hs.wav");
        t.foulSfx = Load<AudioClip>(Art + "Sounds/foul.wav");
        t.newTurnSfx = Load<AudioClip>(Art + "Sounds/newturn.wav");
        t.hitBallSfx = Load<AudioClip>(Art + "Sounds/cue_hit01.wav");
        AudioClip point = Load<AudioClip>(Art + "Sounds/point_4ball.wav");
        t.successSfx = point;
        t.winnerSfx = point;
        t.pointMadeSfx = point;
        t.hitsSfx = new[]
        {
            Load<AudioClip>(Art + "Sounds/hit01.wav"), Load<AudioClip>(Art + "Sounds/hit02.wav"),
            Load<AudioClip>(Art + "Sounds/hit03.wav"), Load<AudioClip>(Art + "Sounds/hit04.wav"),
            Load<AudioClip>(Art + "Sounds/hit05.wav"),
        };

        if (root.GetComponent<AudioSource>() == null) Problem("the root has no AudioSource (BilliardsTable plays its main sounds there)");
        EditorUtility.SetDirty(t);
    }

    // ------------------------------------------------------------------ cues, marker, bonk, desktop view (M5)

    private static void WireCues(Transform root, BilliardsTable t, BilliardsMenu menu)
    {
        Transform core = Find(root, "Core Table Code");
        t.cuePickups = new STPickup[2];
        for (int team = 0; team < 2; team++)
        {
            string n = "Team " + (team + 1);
            Transform main = Find(core, n + " Main Grip");
            Transform off = Find(main, n + " Offhand Grip");
            STPickup mainPickup = Pickup(main.gameObject, "Cue");
            STPickup offPickup = Pickup(off.gameObject, "Cue");
            t.cuePickups[team] = mainPickup;

            BilliardsCueOffhand offhand = Replace<BilliardsCueOffhand>(off.gameObject);
            offhand.space = core;
            offhand.pickup = offPickup;
            EditorUtility.SetDirty(offhand);

            BilliardsCue cue = Replace<BilliardsCue>(main.gameObject);
            cue.table = t;
            cue.team = team;
            cue.otherHand = offhand;
            cue.cueParent = Find(core, n + " Cue Parent");
            cue.pickup = mainPickup;
            cue.otherPickup = offPickup;
            cue.gripRenderer = main.GetComponent<MeshRenderer>();
            cue.otherGripRenderer = off.GetComponent<MeshRenderer>();
            EditorUtility.SetDirty(cue);
        }

        GameObject marker = Find(core, "marker").gameObject;
        t.markerPickup = Pickup(marker, "Cue ball");
        BilliardsMarker markerScript = Replace<BilliardsMarker>(marker);
        markerScript.table = t;
        markerScript.marker = t.markerPickup;
        EditorUtility.SetDirty(markerScript);
        EditorUtility.SetDirty(t);

        Transform cueBall = Find(core, "Table Surface/Cue Ball");
        BilliardsCueBall bonk = Replace<BilliardsCueBall>(cueBall.gameObject);
        bonk.source = cueBall.GetComponent<AudioSource>();
        bonk.body = cueBall.GetComponent<Rigidbody>();
        if (bonk.source == null || bonk.body == null) Problem("the Cue Ball needs an AudioSource and a Rigidbody for the bonk");
        EditorUtility.SetDirty(bonk);

        WireDesktopView(core, t, menu);
    }

    private static STPickup Pickup(GameObject go, string text)
    {
        STPickup pickup = Replace<STPickup>(go);
        pickup.pickupable = false; // the scripts allow it (cue access, ball in hand)
        pickup.DisallowTheft = false; // VRCBCE allowed taking a cue from a team mate
        pickup.InteractionText = text;
        pickup.UseText = "";
        pickup.proximity = 2f;
        EditorUtility.SetDirty(pickup);
        return pickup;
    }

    // VRCBCE desktop_camera: under the Desktop UI, 2.1 m over the table looking down, perspective 60 degrees.
    private static void WireDesktopView(Transform core, BilliardsTable t, BilliardsMenu menu)
    {
        Transform camT = core.Find("Desktop Camera");
        if (camT != null) Object.DestroyImmediate(camT.gameObject); // rebuilt every run
        GameObject camGo = new GameObject("Desktop Camera");
        camT = camGo.transform;
        camT.SetParent(core, false);
        camT.localPosition = new Vector3(0.108f, 2.1f, 0f);
        camT.localRotation = Quaternion.Euler(90f, 0f, 0f);

        STCamera cam = camGo.AddComponent<STCamera>();
        cam.fieldOfView = 60f;
        cam.orthographic = false;
        cam.nearClip = 0.01f;
        cam.blendInSeconds = 0f; // VRCBCE cut to its camera
        cam.blendOutSeconds = 0f;
        cam.hidePlayerHud = false; // phones need their on-screen controls
        cam.lockMovement = true;
        cam.lockLook = true;
        cam.activateOnEnable = false;

        BilliardsDesktopView view = camGo.AddComponent<BilliardsDesktopView>();
        view.table = t;
        view.poolMenu = menu;
        view.cam = cam;
        view.cueParents = new[] { Find(core, "Team 1 Cue Parent"), Find(core, "Team 2 Cue Parent") };
        BuildHud(camT, view);
        EditorUtility.SetDirty(view);
    }

    // A Screen Space canvas (StageTime's HUD rule: drawn on desktop and phones, hidden in VR; the runtime owns
    // canvas.enabled, so the view shows it with SetActive). It scales with the screen (1280 x 720 reference, half
    // width, half height) and everything is anchored to an edge, so a portrait phone keeps it all on screen: the status
    // and the controls at the top, the tilt bar on the left, the spin circle and the power bar on the right. The middle
    // and the bottom corners stay clear for the table and a phone's on-screen controls. Everything sits under "Safe
    // Area", which the view stretches to StageTimeScreen.safeAreaMin/Max (notches, rounded corners, system bars).
    private static void BuildHud(Transform cam, BilliardsDesktopView view)
    {
        TMP_FontAsset font = Load<TMP_FontAsset>(Art + "Fonts/Calistoga SDF.asset");
        Sprite knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");

        GameObject hud = new GameObject("Desktop HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        hud.transform.SetParent(cam, false);
        Canvas canvas = hud.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        CanvasScaler scaler = hud.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        GameObject safe = new GameObject("Safe Area", typeof(RectTransform));
        RectTransform hudT = (RectTransform)safe.transform;
        hudT.SetParent(hud.transform, false);
        hudT.anchorMin = Vector2.zero;
        hudT.anchorMax = Vector2.one;
        hudT.offsetMin = Vector2.zero;
        hudT.offsetMax = Vector2.zero;

        view.hud = hud;
        view.hudSafeArea = hudT;
        view.statusText = Label(hudT, "Status", new Vector2(0f, -50f), new Vector2(-60f, 56f), "", 34f, font);
        Stretch(view.statusText.rectTransform, 1f);
        view.statusText.enableAutoSizing = true;
        view.statusText.fontSizeMin = 16f;
        view.statusText.fontSizeMax = 34f;
        view.controlsText = Label(hudT, "Controls", new Vector2(0f, -128f), new Vector2(-60f, 84f), "", 20f, font);
        Stretch(view.controlsText.rectTransform, 1f);
        view.controlsText.enableAutoSizing = true;
        view.controlsText.fontSizeMin = 11f;
        view.controlsText.fontSizeMax = 20f;

        view.tiltFill = Bar(hudT, "Cue Tilt", new Vector2(0f, 0.5f), new Vector2(50f, -40f), new Color(0.3f, 0.75f, 1f, 0.9f), font);
        view.powerFill = Bar(hudT, "Shot Power", new Vector2(1f, 0.5f), new Vector2(-50f, -40f), new Color(1f, 0.55f, 0.1f, 0.9f), font);

        RectTransform spin = UiImage(hudT, "Spin", new Vector2(-165f, 60f), new Vector2(130f, 130f), new Color(1f, 1f, 1f, 0.35f), knob);
        Anchor(spin, new Vector2(1f, 0.5f));
        view.spinDot = UiImage(spin, "Spin Dot", Vector2.zero, new Vector2(22f, 22f), new Color(1f, 0.15f, 0.15f, 1f), knob);
        view.spinRadius = 54f;
        Label(spin, "Spin Label", new Vector2(0f, 84f), new Vector2(140f, 30f), "SPIN", 20f, font);
        hud.SetActive(false);
    }

    private static void Anchor(RectTransform rt, Vector2 anchor)
    {
        Vector2 position = rt.anchoredPosition;
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.anchoredPosition = position;
    }

    // Spans the canvas's width at height anchorY; sizeDelta.x is then the (negative) total side margin.
    private static void Stretch(RectTransform rt, float anchorY)
    {
        Vector2 position = rt.anchoredPosition;
        Vector2 size = rt.sizeDelta;
        rt.anchorMin = new Vector2(0f, anchorY);
        rt.anchorMax = new Vector2(1f, anchorY);
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
    }

    private static Transform Bar(RectTransform parent, string name, Vector2 anchor, Vector2 position, Color colour, TMP_FontAsset font)
    {
        const float height = 300f;
        RectTransform back = UiImage(parent, name, position, new Vector2(32f, height), new Color(0f, 0f, 0f, 0.5f), null);
        Anchor(back, anchor);
        RectTransform fill = UiImage(back, "Fill", Vector2.zero, new Vector2(32f, height), colour, null);
        fill.anchorMin = new Vector2(0.5f, 0f);
        fill.anchorMax = new Vector2(0.5f, 0f);
        fill.pivot = new Vector2(0.5f, 0f); // scaled on Y from the bottom
        fill.anchoredPosition = Vector2.zero;
        fill.localScale = new Vector3(1f, 0f, 1f);
        // Under the bar, kept inside the screen edge it sits on.
        TMP_Text label = Label(back, "Label", new Vector2((0.5f - anchor.x) * 60f, -height * 0.5f - 22f), new Vector2(120f, 30f), name.ToUpperInvariant(), 18f, font);
        label.alignment = anchor.x < 0.5f ? TextAlignmentOptions.Left : TextAlignmentOptions.Right;
        return fill;
    }

    private static RectTransform UiImage(Transform parent, string name, Vector2 position, Vector2 size, Color colour, Sprite sprite)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.color = colour;
        image.raycastTarget = false;
        return rt;
    }

    private static TMP_Text Label(Transform parent, string name, Vector2 position, Vector2 size, string text, float fontSize, TMP_FontAsset font)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
        TextMeshProUGUI label = go.GetComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.text = text;
        label.fontSize = fontSize;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.Normal;
        return label;
    }

    // ------------------------------------------------------------------ menu

    private static void WireMenu(Transform m, BilliardsMenu menu)
    {
        const string panel = "Main Menu/Players/Background Panel/";
        menu.selectedColor = Color.white;
        menu.unselectedColor = new Color(0.5f, 0.5f, 0.5f, 1f);
        menu.useUnityUI = true;
        menu.player1UIButton = Find(m, panel + "Player1Button").GetComponent<Button>();
        menu.player2UIButton = Find(m, panel + "Player2Button").GetComponent<Button>();
        menu.player3UIButton = Find(m, panel + "Player3Button").GetComponent<Button>();
        menu.player4UIButton = Find(m, panel + "Player4Button").GetComponent<Button>();
        menu.resetGameButton = Find(m, "Reset Table Button").gameObject;
        menu.lockMenu = Find(m, "Enable Table Button").gameObject;
        menu.mainMenu = Find(m, "Main Menu").gameObject;
        menu.startGameButton = Find(m, panel + "Start").gameObject;
        menu.leaveButton = Find(m, panel + "Leave").gameObject;

        menu.gameModeTxt = Text(m, "Main Menu/Gamemode Category/GameModeReadout/GamemodeText");
        menu.gameModeButtons = new Image[0];
        menu.uSA8BallString = "American 8-Ball";
        menu.uSA9BallString = "American 9-Ball";
        menu.jP4BallString = "Japanese 4-Ball";
        menu.kN4BallString = "Korean 4-Ball";
        menu.threeCushionCaromString = "Three Cushion Carom";

        menu.toggleGuideLineButtonsActive = true;
        menu.guidelineStatus = Text(m, "Main Menu/Guides/GuideStatusText");
        menu.guideLineButtons = new Image[0];
        menu.guidelineEnabledString = "Guideline On";
        menu.guidelineDisabledString = "Guideline Off";
        menu.uiGuideToggle = Find(m, "Main Menu/Guides/GuideToggle").GetComponent<Animator>();

        menu.timer = Text(m, "Main Menu/Timer/TimerText");
        menu.noTimerText = "No Limit";
        menu.timerValueText = "{}s";
        menu.visibleTimerDuringGame = Text(m, "In-Game UI Canvas/LookAtHead/Timer Text");
        menu.timerCountdown = Find(m, "In-Game UI Canvas/LookAtHead/Timer Circle").GetComponent<Image>();
        menu.timerOutputFormat = "{}";

        menu.teamsTxt = Text(m, "Main Menu/Teams/TeamStatus");
        menu.teamsButtons = new Image[0];
        menu.oneVOneString = "Teams: NO";
        menu.twoVTwoString = "Teams: YES";
        menu.uiTeamToggle = Find(m, "Main Menu/Teams/TeamToggle").GetComponent<Animator>();

        menu.defaultEmptyPlayerSlotText = "Open Slot";
        menu.player1MenuText = Text(m, panel + "Player1Button/Player1MenuText");
        menu.player2MenuText = Text(m, panel + "Player2Button/Player2MenuText");
        menu.player3MenuText = Text(m, panel + "Player3Button/Player3MenuText");
        menu.player4MenuText = Text(m, panel + "Player4Button/Player4MenuText");

        // VRCBCE: scores = [Score Canvas] (the mirror is off); the texts are found under it by name.
        menu.inGameScoreDisplay = Find(m, "Score Canvas").gameObject;
        menu.tableInfoScreen = Find(m, "Info Canvas").gameObject;
        menu.player1Scores = new[] { Text(m, "Score Canvas/Player 1 Score Text") };
        menu.player2Scores = new[] { Text(m, "Score Canvas/Player 2 Score Text") };
        menu.player3Scores = new[] { Text(m, "Score Canvas/Player 3 Score Text") };
        menu.player4Scores = new[] { Text(m, "Score Canvas/Player 4 Score Text") };
        menu.teamAScores = new[] { Text(m, "Score Canvas/Team A Score") };
        menu.teamBScores = new[] { Text(m, "Score Canvas/Team B Score") };
        menu.winnerText = Text(m, "In-Game UI Canvas/LookAtHead/Winnerinfo");
        menu.gameResetText = "The game was ended!";

        menu.tableUI = Find(m, "In-Game UI Canvas/LookAtHead");
        menu.lookAtHeadLerp = 0.5f;
        EditorUtility.SetDirty(menu);
    }

    // ------------------------------------------------------------------ buttons (porting-notes.md "Menu UI events")

    private static void WireButtons(Transform root, Transform m, BilliardsTable t)
    {
        const string modes = "Main Menu/Gamemode Category/GameModes/";
        const string panel = "Main Menu/Players/Background Panel/";
        Click(m, modes + "8Ball", t._Select8Ball);
        Click(m, modes + "9Ball", t._Select9Ball);
        Click(m, modes + "Korean", t._Select4BallKorean);
        Click(m, modes + "Japanese", t._Select4BallJapanese);
        Click(m, modes + "3CC", t._SelectThreeCushionCarom);
        Click(m, "Main Menu/Guides/GuideToggle", t._SwitchGuideMode);
        Click(m, "Main Menu/Timer/TimerMinusButton", t._DecreaseTimer);
        Click(m, "Main Menu/Timer/TimerPlusButton", t._IncreaseTimer);
        Click(m, "Main Menu/Teams/TeamToggle", t._SwitchTeams);
        Click(m, panel + "Player1Button", t._SignUpAsPlayer1);
        Click(m, panel + "Player2Button", t._SignUpAsPlayer2);
        Click(m, panel + "Player3Button", t._SignUpAsPlayer3);
        Click(m, panel + "Player4Button", t._SignUpAsPlayer4);
        Click(m, panel + "Start", t._StartGame);
        Click(m, panel + "Exit", t._LockTable);
        Click(m, panel + "Leave", t._LeaveGame);

        // VRCBCE's three interact buttons become uGUI buttons on their world-space canvases.
        Click(m, "Enable Table Button/Canvas/Image", t._UnlockTable, true);
        Click(m, "Reset Table Button/Canvas/Image", t._EndGame, true);
        Click(root, "UI Toggle/Canvas/Image", t._ToggleMenu, true);
    }

    private static void Click(Transform parent, string path, UnityAction action, bool addButton = false)
    {
        Transform target = Find(parent, path);
        if (target == null) return;
        Button button = target.GetComponent<Button>();
        if (button == null)
        {
            if (!addButton)
            {
                Problem("no Button on " + path);
                return;
            }
            button = target.gameObject.AddComponent<Button>();
            button.targetGraphic = target.GetComponent<Graphic>();
            button.transition = Selectable.Transition.ColorTint;
        }
        Navigation navigation = button.navigation;
        navigation.mode = Navigation.Mode.None;
        button.navigation = navigation;
        while (button.onClick.GetPersistentEventCount() > 0) UnityEventTools.RemovePersistentListener(button.onClick, 0);
        UnityEventTools.AddVoidPersistentListener(button.onClick, action);
        EditorUtility.SetDirty(button);
        log.Append("button ").Append(path).Append(" -> ").AppendLine(action.Method.Name);
    }

    // ------------------------------------------------------------------ helpers

    private static T Replace<T>(GameObject go) where T : Component
    {
        T existing = go.GetComponent<T>();
        return existing != null ? existing : go.AddComponent<T>();
    }

    private static Transform Find(Transform parent, string path)
    {
        Transform found = parent.Find(path);
        if (found == null) Problem($"missing '{path}' under '{parent.name}'");
        return found;
    }

    private static TMP_Text Text(Transform parent, string path)
    {
        Transform found = Find(parent, path);
        TMP_Text text = found != null ? found.GetComponent<TMP_Text>() : null;
        if (found != null && text == null) Problem("no text on " + path);
        return text;
    }

    private static T Load<T>(string path) where T : Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null) Problem("missing asset " + path);
        return asset;
    }

    private static Mesh LoadMesh(string path, string name)
    {
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
        {
            if (asset is Mesh mesh && mesh.name == name) return mesh;
        }
        Problem("missing mesh " + name + " in " + path);
        return null;
    }

    private static void Problem(string message)
    {
        problems++;
        log.Append("PROBLEM: ").AppendLine(message);
    }
}
