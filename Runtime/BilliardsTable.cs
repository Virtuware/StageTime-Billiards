using StageTime.SDK;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One billiards table: game state, rules, physics, sounds and networking. A port of VRCBilliards Community Edition's
/// PoolStateManager (MIT, partials Base, Commands, EightBall, NineBall, Carom, ThreeCushionCarom merged here; StageTime
/// scripts are one class per file). Constants and formulas are VRCBCE's. All ball maths runs in the local space of
/// <see cref="tableSurface"/>, so any number of tables can stand at any position, rotation and scale.
/// UI buttons call this script's events directly; <see cref="BilliardsMenu"/> only displays (StageTime scripts must
/// not call back into a script that is running, which VRCBCE's menu → manager → menu calls would do).
/// </summary>
public class BilliardsTable : StageTimeBehaviour
{
    // ------------------------------------------------------------------ constants (VRCBCE)

    // Game modes (VRCBCE's GameMode enum, same order and values).
    private const int ModeEightBall = 0;
    private const int ModeNineBall = 1;
    private const int ModeKoreanCarom = 2;
    private const int ModeJapaneseCarom = 3;
    private const int ModeThreeCushionCarom = 4;

    // Reset reasons (VRCBCE's ResetReason enum).
    private const int ResetInstanceOwner = 0;
    private const int ResetPlayer = 1;
    private const int ResetInvalidState = 2;
    private const int ResetPlayerLeft = 3;

    private const int NUMBER_OF_SIMULATED_BALLS = 16;
    // The table's colliders and balls are on Walkthrough, so players walk into the table. The cue ball flies off the
    // table on Default (it hits players, for the bonk) and goes back to Walkthrough when it is kinematic again.
    private const int WalkthroughLayer = 17;
    private const int DefaultLayer = 0;
    private const float RANDOMIZE_F = 0.0001f;
    private const float SIN_A = 0.28078832987f;
    private const float COS_A = 0.95976971915f;
    private const float F = 1.72909790282f;
    private const float CUE_MASS = 0.5f;
    private const float m_e = 0.02f;
    private const float FloatMax = 3.40282347E+38f;

    // Most simulation time per frame (VRCBCE: 0.1 s on PC, ~8 steps; 0.05 s on Quest, ~4 steps). One bundle script runs
    // on every device, so Start picks by StageTimeInput.deviceClass. A capped frame only slows the balls down: the steps
    // themselves are the same everywhere, so clients still agree.
    private const float SimulationCapDesktop = 0.1f;
    private const float SimulationCapOther = 0.05f;

    // VRCBCE ShotGuideController.maxLengthOfLine on the table.
    private const float GuidelineMaxLength = 2f;

    // Fastest VR cue strike (m/s). VRCBCE capped it at 999; a hitch or a tracking jump could then fire the ball off at
    // any speed. A hard break is about 10 m/s and the desktop's strongest shot 7 m/s.
    private const float MaxCueStrikeSpeed = 20f;

    // CueState bits (read by BilliardsCue once a frame; the respawn serial sits above them).
    public const int CueStateAccessTeam1 = 1 << 0;
    public const int CueStateAccessTeam2 = 1 << 1;
    public const int CueStateTableActive = 1 << 2;
    public const int CueStateInDesktopView = 1 << 3;
    public const int CueStateCanEnterDesktopView = 1 << 4;
    public const int CueStateSerialShift = 8;

    // Synced flag bits (VRCBCE's synced bools, packed into one word).
    private const uint FlagTurnIsRunning = 1u << 0;
    private const uint FlagPlayerAllowedToPlay = 1u << 1;
    private const uint FlagGuideLineEnabled = 1u << 2;
    private const uint FlagTeam2Turn = 1u << 3;
    private const uint FlagFoul = 1u << 4;
    private const uint FlagGameOver = 1u << 5;
    private const uint FlagOpen = 1u << 6;
    private const uint FlagTeam2Blue = 1u << 7;
    private const uint FlagGameInMenus = 1u << 8;
    private const uint FlagTeam2Winner = 1u << 9;
    private const uint FlagTableLocked = 1u << 10;
    private const uint FlagTeams = 1u << 11;
    private const uint FlagRepositioningCueBall = 1u << 12;
    private const uint FlagGameBreak = 1u << 13;
    private const uint FlagGameWasReset = 1u << 14;

    // ------------------------------------------------------------------ Inspector: dependencies

    [Header("Dependencies")]
    public BilliardsMenu poolMenu;

    // ------------------------------------------------------------------ Inspector: table dimensions (VRCBCE)

    [Header("Table Dimensions (half extents, metres)")]
    public float tableWidth = 1.1f;
    public float tableHeight = 0.64f;
    public Vector3 cornerPocket = new Vector3(1.135f, 0.0f, 0.685f);
    public Vector3 middlePocket = new Vector3(0.0f, 0.0f, 0.72f);
    public float pocketOuterRadius = 0.11f;
    public float pocketInnerRadius = 0.078f;
    public float ballDiameter = 0.06f;
    public float SPOT_POSITION_X = 0.5334f;
    public float SPOT_CAROM_X = 0.8001f;
    public float BALL_PL_X = 0.03f;
    public float BALL_PL_Y = 0.05196152422f;

    [Header("Simulation")]
    public float TIME_PER_STEP = 0.0125f;
    public float EARTH_GRAVITY = 9.80665f;
    public float MASS_OF_BALL = 0.165f;
    public Vector3 CONTACT_POINT = new Vector3(0.0f, -0.03f, 0.0f);

    [Header("Options")]
    public bool fakeBallShadows = true;
    public bool tableModelHasRails;
    [Range(0f, 5f)] public float introAnimationLength = 2.0f;
    [Range(10, 50)] public int scoreNeededToWinCarom = 10;
    public float desktopAngleIncrement = 15f;

    [Header("Colours")]
    [ColorUsage(true, true)] public Color tableBlue = new Color(0.0f, 0.5f, 1.5f, 1.0f);
    [ColorUsage(true, true)] public Color tableOrange = new Color(1.5f, 0.5f, 0.0f, 1.0f);
    [ColorUsage(true, true)] public Color tableRed = new Color(1.4f, 0.0f, 0.0f, 1.0f);
    [ColorUsage(true, true)] public Color tableWhite = new Color(1.0f, 1.0f, 1.0f, 1.0f);
    [ColorUsage(true, true)] public Color tableBlack = new Color(0.01f, 0.01f, 0.01f, 1.0f);
    [ColorUsage(true, true)] public Color tableYellow = new Color(2.0f, 1.0f, 0.0f, 1.0f);
    [ColorUsage(true, true)] public Color tableLightBlue = new Color(0.45f, 0.9f, 1.5f, 1.0f);
    public Color markerOK = new Color(0.0f, 1.0f, 0.0f, 1.0f);
    public Color markerNotOK = new Color(1.0f, 0.0f, 0.0f, 1.0f);
    public Color gripColourActive = new Color(0.0f, 0.5f, 1.1f, 1.0f);
    public Color gripColourInactive = new Color(0.34f, 0.34f, 0.34f, 1.0f);
    public Color fabricGray = new Color(0.3f, 0.3f, 0.3f, 1.0f);
    public Color fabricBlue = new Color(0.1f, 0.6f, 1.0f, 1.0f);
    public Color fabricGreen = new Color(0.15f, 0.75f, 0.3f, 1.0f);

    [Header("Shader properties")]
    public string uniformTableColour = "_EmissionColor";
    public string uniformMarkerColour = "_Color";
    public string uniformCueColour = "_EmissionColor";
    public string uniformClothColour = "_ClothColour";
    public string uniformBallTexture = "_BaseMap";

    [Header("Table objects")]
    public Transform tableSurface;
    [Tooltip("Cue, black, blue 1-7 ascending, orange 9-15 ascending.")]
    public Transform[] ballTransforms;
    public MeshRenderer[] ballRenderers;
    [Tooltip("The fake shadow of each ball, same order as the balls.")]
    public Transform[] ballShadows;
    public GameObject shadows;
    public Transform sunkBallsPositionRoot;
    public ParticleSystem plusOneParticleSystem;
    public ParticleSystem minusOneParticleSystem;
    public GameObject guideline;
    public GameObject devhit;
    public GameObject marker;
    [Tooltip("The marker's ST Pickup (VRCBCE's VRC_Pickup on the marker): pickupable for the player with ball in hand.")]
    public STPickup markerPickup;
    public GameObject marker9ball;
    public GameObject pocketBlockers;
    public MeshRenderer tableRenderer;
    public Texture[] sets;
    [Tooltip("Carom cue balls: [0] white, [1] yellow (balls_all Ball_00, Ball_00_1). 8-ball and 9-ball put [0] back on the cue ball.")]
    public Mesh[] cueballMeshes;
    [Tooltip("The 9-ball's own mesh (balls_all Ball_9); carom modes use ball 9 as the yellow cue ball.")]
    public Mesh nineBall;

    [Header("Cues")]
    [Tooltip("The two main grips (VRCBCE poolCues / playerTotems).")]
    public GameObject[] playerTotems;
    public GameObject[] cueTips;
    public MeshRenderer[] cueRenderObjs;
    [Tooltip("Grip renderers whose material shows the active team: [team 1 main, team 2 main, team 1 offhand, team 2 offhand]. VRCBCE changed the shared grip materials; per-table instances keep tables independent.")]
    public MeshRenderer[] cueGrips;
    public GameObject[] desktopCueParents;
    [Tooltip("The main grips' ST Pickups [team 1, team 2]: the hit pulses the hand holding the turn's grip.")]
    public STPickup[] cuePickups;
    [Tooltip("Strength of the VR controller pulse when the local player's cue strikes the cue ball (0 = none).")]
    [Range(0f, 1f)] public float hitHapticAmplitude = 0.6f;

    [Header("Audio")]
    public GameObject audioSourcePoolContainer;
    public AudioSource cueTipSrc;
    public AudioClip introSfx;
    public AudioClip sinkSfx;
    public AudioClip successSfx;
    public AudioClip foulSfx;
    public AudioClip winnerSfx;
    public AudioClip[] hitsSfx;
    public AudioClip newTurnSfx;
    public AudioClip pointMadeSfx;
    public AudioClip hitBallSfx;

    [Header("Debug")]
    public bool enableLogging;
    [Tooltip("Logs an error when a snapshot is sent while an object ball is still moving (the sync only carries the cue ball's motion).")]
    public bool debugChecks = true;
    [Tooltip("_DebugShoot: aim direction in table space, degrees from +X towards +Z (0 = from the head spot towards the rack, 180 = away from it).")]
    public float debugShotAngle;
    [Tooltip("_DebugShoot: cue elevation in degrees (0 = level).")]
    public float debugShotElevation;
    [Tooltip("_DebugShoot: cue speed in m/s (VRCBCE caps cue speed at 999). 6-8 is a soft shot, not a firm break.")]
    public float debugShotSpeed = 6f;
    [Tooltip("_DebugShoot: strike offset on the ball as a fraction of its radius (x = right, y = up).")]
    public Vector2 debugShotSpin;
    [Tooltip("_DebugPlaceCueBall: where ball in hand puts the cue ball (table space).")]
    public Vector3 debugCuePlacement = new Vector3(-0.5334f, 0f, 0f);

    // ------------------------------------------------------------------ synced snapshot (53 words)

    // VRCBCE syncs its working state directly; StageTime sends changed words automatically, so the working state
    // stays unsynced. RefreshNetworkData() asks for a snapshot (VRCBCE: RequestSerialization()) and LateUpdate copies
    // the working state here once, after everything that frame changed it, as Udon serializes after the frame.
    [Synced] private Vector2[] syncPositions = new Vector2[NUMBER_OF_SIMULATED_BALLS]; // 32 words, table space x/z
    [Synced] private Vector3 syncCueVelocity;                                          // 3
    [Synced] private Vector3 syncCueAngularVelocity;                                   // 3
    [Synced] private uint syncPocketed;                                                // 1, bit i = ball i
    [Synced] private uint syncFlags;                                                   // 1, Flag* bits
    [Synced] private int syncTimer;                                                    // 1
    [Synced] private uint syncGameID;                                                  // 1
    [Synced] private uint syncTurnID;                                                  // 1
    [Synced] private int[] syncScores = new int[2];                                    // 2
    [Synced] private int syncGameMode;                                                 // 1
    [Synced] private int[] syncPlayerIDs = new int[4];                                 // 4
    [Synced] private int syncResetReason;                                              // 1
    [Synced] private uint syncSeq;                                                     // 1, +1 per snapshot
    [Synced] private int syncWriter;                                                   // 1, player id of the writer

    // ------------------------------------------------------------------ working state (VRCBCE's synced fields)

    private bool turnIsRunning;
    private int timerSecondsPerShot;
    private bool isPlayerAllowedToPlay;
    private bool guideLineEnabled = true;
    private bool[] ballsArePocketed = new bool[NUMBER_OF_SIMULATED_BALLS];
    private bool isTeam2Turn;
    private bool isFoul;
    private bool isGameOver;
    private bool isOpen = true;
    private bool isTeam2Blue;
    private bool isGameInMenus = true;
    private bool isTeam2Winner;
    private bool isTableLocked = true;
    private bool isTeams;
    private uint gameID;
    private uint turnID;
    private bool isRepositioningCueBall;
    private bool _isGameBreak;
    private int[] scores = new int[2];
    private Vector3[] currentBallPositions = new Vector3[NUMBER_OF_SIMULATED_BALLS];
    private Vector3[] currentBallVelocities = new Vector3[NUMBER_OF_SIMULATED_BALLS];
    private Vector3[] currentAngularVelocities = new Vector3[NUMBER_OF_SIMULATED_BALLS];
    private int gameMode;
    private int player1ID;
    private int player2ID;
    private int player3ID;
    private int player4ID;
    private bool gameWasReset;
    private int latestResetReason;

    // ------------------------------------------------------------------ local state (VRCBCE)

    private bool[] oldBallsArePocketed = new bool[NUMBER_OF_SIMULATED_BALLS];
    private bool oldIsTeam2Turn;
    private bool oldOpen;
    private bool oldIsGameInMenus;
    private uint oldGameID;
    private uint lastAppliedSeq;     // with lastAppliedWriter: the snapshot this client last wrote or applied
    private int lastAppliedWriter;
    private bool isSerializeRequested;
    private bool isCatchingUp;       // applying the first snapshot (late join): keep its state, set up visuals only

    private float BALL_DIAMETER_SQUARED_MINUS_EPSILON;
    private float ballRadius;
    private float ONE_OVER_BALL_RADIUS;
    private float BALL_DIAMETER_SQUARED;
    private float BALL_RADIUS_SQUARED;
    private float POCKET_INNER_RADIUS_SQUARED;
    private float accumulatedTime;
    private float MAX_SIMULATION_TIME_PER_FRAME = SimulationCapOther;
    private LineRenderer guidelineLine;
    private Transform tableMeshRoot;
    private MeshFilter cueBallFilter;
    private MeshFilter nineBallFilter;
    private float tableWidthMinusHeight;
    private Vector3 vA, vB, vC, vD, vX, vY, vZ, vW;
    private Vector3 pK, pL, pN, pO, pP, pQ, pR, pT, pS;
    private Vector3 vAvD, vAvDNormal, vBvY, vBvYNormal, vCvZNormal;
    private Vector3 vAvBNormal = new Vector3(0.0f, 0.0f, -1.0f);
    private Vector3 vCvWNormal = new Vector3(-1.0f, 0.0f, 0.0f);
    private Vector3 signPos = new Vector3(0.0f, 1.0f, 0.0f);

    private bool isCueOutOfBounds;
    private bool IsCueInPlay => !isCueOutOfBounds && !ballsArePocketed[0];
    private bool IsCarom => gameMode == ModeKoreanCarom || gameMode == ModeJapaneseCarom || gameMode == ModeThreeCushionCarom;

    private Rigidbody[] ballRigidbodies;
    private MeshRenderer[] shadowRenders;
    private float ballShadowOffset;
    private bool shadowsFollowBalls = true;
    // M7: the shadows only need moving when a ball can have moved. In a game they follow every frame; in the menus only
    // after a layout (shadowsDirty) or while a pocketed ball still falls under Unity physics (fallingBalls, bit i = ball i).
    private bool shadowsDirty = true;
    private uint fallingBalls;
    private Color[] ballColors = new Color[NUMBER_OF_SIMULATED_BALLS];
    private Material[] tableMaterials;
    private Color appliedTableColour; // what tableMaterials last got, so an unchanged colour isn't set again
    private bool isTableColourApplied;
    private Material[] cueMaterials = new Material[2];
    private Material[] gripMaterials;
    private Material markerMaterial;
    private Transform markerTransform;
    private GameObject cueTip;
    private AudioSource mainSrc;
    private AudioSource[] ballPool;
    private Transform[] ballPoolTransforms;
    private TMP_Text timerText;
    private string timerOutputFormat = "{}";
    private bool isTimerShown = true; // the timer widgets may show something, so the next frame without a timer clears them
    private Image timerCountdown;

    private bool isArmed;
    private int localPlayerID = -1;
    private bool isUpdateLocked;
    private int firstHitBallThisTurn;
    private int secondBallHitThisTurn;
    private int thirdBallHitThisTurn;
    private int cushionsHitThisTurn;
    private bool isSimulatedByUs;
    private float introAnimTimer;
    private float remainingTime;
    private bool isTimerRunning;
    private bool isMadePoint;
    private bool isMadeFoul;
    private bool isGameModePractice;
    private bool playerIsTeam2;
    private Color tableSrcColour = new Color(1.0f, 1.0f, 1.0f, 1.0f);
    private Color tableCurrentColour = new Color(1.0f, 1.0f, 1.0f, 1.0f);
    private Color pointerColour0;
    private Color pointerColour1;
    private Color pointerColour2;
    private Color pointerColourErr;
    private Color pointerClothColour;
    private bool isDesktopLocalTurn;
    private bool isPlayerInVR;
    private int networkingLocalPlayerID;
    private bool fourBallCueLeftTable;
    private bool hasRunSyncOnce;
    private bool isMenuRepushPending; // the first snapshot's menu calls may have been dropped (see ReadNetworkData)
    private float cueTipTravelTime; // the frame time over which the cue moved its tip to where Update reads it
    private bool _preventEndOfTurn;
    private bool isCueBallDonking;
    private bool hasFoulBeenPlayedThisTurn;
    private bool isNearTable;
    private bool canEnterDesktopTopDownView;
    private int numberOfCuesHeldByLocalPlayer;

    // ------------------------------------------------------------------ read by the cues and the desktop view (M5)
    // The cues (BilliardsCue) and the desktop view (BilliardsDesktopView) read these each frame and call the table; the
    // table never calls them. (Re-entrant calls work from SDK 0.5, but the reads are cheap and the cue needs one a frame.)

    /// <summary>A game is running (VRCBCE PoolCue.tableIsActive).</summary>
    public bool TableIsActive => !isGameInMenus;

    /// <summary>Goes up when every cue goes back to its rack (VRCBCE's cue._Respawn(true) on game over and reset).</summary>
    public int CueRespawnSerial { get; private set; }

    /// <summary>The local player is in this table's desktop view (VRCBCE isInDesktopTopDownView).</summary>
    public bool IsInDesktopView { get; private set; }

    /// <summary>The local player may enter the desktop view: on desktop or a phone, near the table, holding a cue.</summary>
    public bool CanEnterDesktopView => canEnterDesktopTopDownView && !isPlayerInVR;

    /// <summary>
    /// What a cue reads every frame, in one call: the CueState* bits (cue access per team, <see cref="TableIsActive"/>,
    /// <see cref="IsInDesktopView"/>, <see cref="CanEnterDesktopView"/>) and <see cref="CueRespawnSerial"/> shifted
    /// left by <see cref="CueStateSerialShift"/>.
    /// </summary>
    public int CueState
    {
        get
        {
            int state = CueRespawnSerial << CueStateSerialShift;
            if (cueAccess[0]) state |= CueStateAccessTeam1;
            if (cueAccess[1]) state |= CueStateAccessTeam2;
            if (!isGameInMenus) state |= CueStateTableActive;
            if (IsInDesktopView) state |= CueStateInDesktopView;
            if (CanEnterDesktopView) state |= CueStateCanEnterDesktopView;
            return state;
        }
    }

    /// <summary>The local player aims the next shot in the desktop view (VRCBCE isDesktopLocalTurn).</summary>
    public bool IsDesktopLocalTurn => isDesktopLocalTurn && !isGameInMenus && isPlayerAllowedToPlay && !turnIsRunning;

    /// <summary>Goes up at the start of each of the local player's turns (VRCBCE resets the desktop hit point then).</summary>
    public int DesktopTurnSerial { get; private set; }

    /// <summary>The cue of the team whose turn it is: 0 or 1 (VRCBCE's desktop cue).</summary>
    public int TurnCueIndex => isTeam2Turn ? 1 : 0;

    /// <summary>The cue ball's position in table space (<see cref="tableSurface"/>).</summary>
    public Vector3 CueBallPosition => currentBallPositions[0];

    /// <summary>The local player has ball in hand and nobody holds the marker.</summary>
    public bool IsLocalBallInHand =>
        !isGameInMenus && isPlayerAllowedToPlay && isRepositioningCueBall && !turnIsRunning && IsLocalTurn() && !IsMarkerHeld();

    /// <summary>The cue ball touches another ball, so it can't be placed there.</summary>
    public bool IsCueBallBlocked => IsCueContacting();

    // Cue input tracking (VR cues and the desktop view drive the cue tips).
    private Vector3 localSpacePositionOfCueTip;
    private Vector3 localSpacePositionOfCueTipLastFrame;
    private Vector3 cueLocalForwardDirection;
    private Vector3 cueArmedShotDirection;
    private float cueFDir;
    private Vector3 raySphereOutput;

    private readonly int[] rackOrder8Ball = { 9, 2, 10, 11, 1, 3, 4, 12, 5, 13, 14, 6, 15, 7, 8 };
    private readonly int[] rackOrder9Ball = { 2, 3, 4, 5, 9, 6, 7, 8, 1 };
    private readonly int[] breakRows9ball = { 0, 1, 2, 1, 0 };
    private readonly bool[] moved = new bool[NUMBER_OF_SIMULATED_BALLS];

    // ================================================================== lifecycle

    private void Start()
    {
        MAX_SIMULATION_TIME_PER_FRAME = StageTimeInput.deviceClass == STDeviceClass.Desktop ? SimulationCapDesktop : SimulationCapOther;

        StageTimePlayer localPlayer = Networking.LocalPlayer;
        networkingLocalPlayerID = localPlayer != null ? localPlayer.playerId : 0;
        isPlayerInVR = localPlayer != null && localPlayer.IsUserInVR();

        tableMaterials = new Material[1];
        tableMaterials[0] = tableRenderer.material; // VRCBCE: tableRenderer.materials (the table mesh has one)

        ballRigidbodies = new Rigidbody[NUMBER_OF_SIMULATED_BALLS];
        for (int i = 0; i < NUMBER_OF_SIMULATED_BALLS; i++) ballRigidbodies[i] = ballTransforms[i].GetComponent<Rigidbody>();

        mainSrc = GetComponent<AudioSource>();
        if (audioSourcePoolContainer != null)
        {
            ballPool = audioSourcePoolContainer.GetComponentsInChildren<AudioSource>();
            ballPoolTransforms = new Transform[ballPool.Length];
            for (int i = 0; i < ballPool.Length; i++) ballPoolTransforms[i] = ballPool[i].transform;
        }

        markerTransform = marker.transform;
        CopyGameStateToOldState();

        markerMaterial = marker.GetComponent<MeshRenderer>().material;
        cueMaterials[0] = cueRenderObjs[0].material;
        cueMaterials[1] = cueRenderObjs[1].material;
        cueMaterials[0].SetColor(uniformCueColour, tableBlack);
        cueMaterials[1].SetColor(uniformCueColour, tableBlack);
        gripMaterials = new Material[cueGrips.Length];
        for (int i = 0; i < cueGrips.Length; i++) gripMaterials[i] = cueGrips[i].material;

        cueTip = cueTips[0];

        // TODO(SDK): VRCBCE turns Table_Probe on and renders it in realtime (ReflectionProbe is not in the script API).

        cueBallFilter = ballTransforms[0].GetComponent<MeshFilter>();
        nineBallFilter = ballTransforms[9].GetComponent<MeshFilter>();
        tableMeshRoot = tableRenderer.transform.parent;

        if (guideline != null)
        {
            guidelineLine = guideline.GetComponent<LineRenderer>();
            guideline.SetActive(false);
        }
        if (devhit != null) devhit.SetActive(false);
        if (marker != null) marker.SetActive(false);
        if (marker9ball != null) marker9ball.SetActive(false);
        if (shadows != null) shadows.SetActive(fakeBallShadows);

        ballShadowOffset = ballTransforms[0].position.y - ballShadows[0].position.y;
        shadowRenders = new MeshRenderer[NUMBER_OF_SIMULATED_BALLS];
        for (int i = 0; i < NUMBER_OF_SIMULATED_BALLS; i++) shadowRenders[i] = ballShadows[i].GetComponent<MeshRenderer>();

        CacheMenuReferences();

        CalculateTableCollisionConstants();

        // Only the first owner writes the initial snapshot. A late joiner keeps lastAppliedSeq at 0, so the join-time
        // OnDeserialization (after Start) applies the table's current state.
        if (Networking.IsOwner(gameObject) && syncSeq == 0) Serialize();
    }

    /// <summary>
    /// The in-game timer widgets live on the menu. Script start order isn't guaranteed, so Update retries until the
    /// menu's references can be read.
    /// </summary>
    private void CacheMenuReferences()
    {
        if (poolMenu == null) return;
        timerText = poolMenu.visibleTimerDuringGame;
        timerCountdown = poolMenu.timerCountdown;
        string format = poolMenu.timerOutputFormat;
        if (!string.IsNullOrEmpty(format)) timerOutputFormat = format;
    }

    private void OnDisable()
    {
        // A disabled table catches up like a late joiner.
        hasRunSyncOnce = false;
    }

    private void Update()
    {
        // VRCBCE runs its desktop view here; BilliardsDesktopView does (it receives the input events).

        if (isMenuRepushPending)
        {
            isMenuRepushPending = false;
            UpdateScores();
            PushMenuState(true);
        }

        if (isGameInMenus) return;

        localSpacePositionOfCueTip = tableSurface.InverseTransformPoint(cueTip.transform.position);
        Vector3 copyOfLocalSpacePositionOfCueTip = localSpacePositionOfCueTip;

        if (isPlayerAllowedToPlay)
        {
            if (isRepositioningCueBall)
            {
                HandleRepositioningCueBall();
                markerMaterial.SetColor(uniformMarkerColour, IsCueContacting() ? markerNotOK : markerOK);
            }

            Vector3 cueballPosition = currentBallPositions[0];
            // Only the player whose turn it is strikes (anyone in practice): a cue armed before the turn ended does nothing.
            if (isArmed && IsLocalTurn()) copyOfLocalSpacePositionOfCueTip = AimAndHitCueBall(copyOfLocalSpacePositionOfCueTip, cueballPosition);
            else HandleGuidelinesAndAimMarkers(copyOfLocalSpacePositionOfCueTip, cueballPosition);
        }

        localSpacePositionOfCueTipLastFrame = copyOfLocalSpacePositionOfCueTip;
        // The cue moves its tip in LateUpdate, so the travel the next Update reads happens over this frame.
        cueTipTravelTime = Time.deltaTime;

        tableCurrentColour = Color.Lerp(tableCurrentColour, tableSrcColour, Time.deltaTime * 3.0f);

        if (timerText == null || timerCountdown == null) CacheMenuReferences();
        if (isTimerRunning) HandleTimerCountdown();
        else if (isTimerShown)
        {
            if (timerText != null) timerText.text = "";
            if (timerCountdown != null) timerCountdown.fillAmount = 0f;
            isTimerShown = timerText == null || timerCountdown == null; // retried until both widgets are known
        }

        // Only this line sets the table colour, so an unchanged colour (the lerp has converged) needs no call.
        Color c = tableCurrentColour;
        if (!isTableColourApplied || c.r != appliedTableColour.r || c.g != appliedTableColour.g || c.b != appliedTableColour.b || c.a != appliedTableColour.a)
        {
            for (int i = 0; i < tableMaterials.Length; i++) tableMaterials[i].SetColor(uniformTableColour, c);
            appliedTableColour = c;
            isTableColourApplied = true;
        }

        if (hasRunSyncOnce && introAnimTimer > 0.0f) HandleIntroAnimation();

        if (turnIsRunning)
        {
            accumulatedTime += Time.deltaTime;
            if (accumulatedTime > MAX_SIMULATION_TIME_PER_FRAME) accumulatedTime = MAX_SIMULATION_TIME_PER_FRAME;
            while (accumulatedTime >= TIME_PER_STEP)
            {
                AdvancePhysicsStep();
                accumulatedTime -= TIME_PER_STEP;
            }
        }

        WriteBallTransforms();
    }

    /// <summary>Moves the balls still in play to their simulated positions.</summary>
    private void WriteBallTransforms()
    {
        shadowsDirty = true;
        if (IsCueInPlay) ballTransforms[0].localPosition = currentBallPositions[0];
        for (int i = 1; i < NUMBER_OF_SIMULATED_BALLS; i++)
        {
            if (!ballsArePocketed[i]) ballTransforms[i].localPosition = currentBallPositions[i];
        }
    }

    private void LateUpdate()
    {
        // Udon serializes a requested snapshot after the frame, so it carries every change made after the request.
        if (isSerializeRequested) Serialize();

        // VRCBCE's PositionConstraints kept each shadow under its ball; constraints are not in the SDK allowlist.
        if (!fakeBallShadows || !shadowsFollowBalls) return;
        // Nothing moves the balls in the menus except a layout or a ball still falling into a pocket (M7).
        if (isGameInMenus && !shadowsDirty && fallingBalls == 0) return;
        shadowsDirty = false;
        for (int i = 0; i < NUMBER_OF_SIMULATED_BALLS; i++)
        {
            Vector3 p = ballTransforms[i].position;
            p.y -= ballShadowOffset;
            ballShadows[i].position = p;
        }
    }

    // ================================================================== networking

    /// <summary>Copies the working state into the synced snapshot (what Udon does when it serializes).</summary>
    private void Serialize()
    {
        if (debugChecks) CheckSnapshotIsAtRest();

        uint pocketed = 0;
        for (int i = 0; i < NUMBER_OF_SIMULATED_BALLS; i++)
        {
            Vector3 p = currentBallPositions[i];
            syncPositions[i] = new Vector2(p.x, p.z);
            if (ballsArePocketed[i]) pocketed |= 1u << i;
        }
        syncCueVelocity = currentBallVelocities[0];
        syncCueAngularVelocity = currentAngularVelocities[0];
        syncPocketed = pocketed;

        uint flags = 0;
        if (turnIsRunning) flags |= FlagTurnIsRunning;
        if (isPlayerAllowedToPlay) flags |= FlagPlayerAllowedToPlay;
        if (guideLineEnabled) flags |= FlagGuideLineEnabled;
        if (isTeam2Turn) flags |= FlagTeam2Turn;
        if (isFoul) flags |= FlagFoul;
        if (isGameOver) flags |= FlagGameOver;
        if (isOpen) flags |= FlagOpen;
        if (isTeam2Blue) flags |= FlagTeam2Blue;
        if (isGameInMenus) flags |= FlagGameInMenus;
        if (isTeam2Winner) flags |= FlagTeam2Winner;
        if (isTableLocked) flags |= FlagTableLocked;
        if (isTeams) flags |= FlagTeams;
        if (isRepositioningCueBall) flags |= FlagRepositioningCueBall;
        if (_isGameBreak) flags |= FlagGameBreak;
        if (gameWasReset) flags |= FlagGameWasReset;
        syncFlags = flags;

        syncTimer = timerSecondsPerShot;
        syncGameID = gameID;
        syncTurnID = turnID;
        syncScores[0] = scores[0];
        syncScores[1] = scores[1];
        syncGameMode = gameMode;
        syncPlayerIDs[0] = player1ID;
        syncPlayerIDs[1] = player2ID;
        syncPlayerIDs[2] = player3ID;
        syncPlayerIDs[3] = player4ID;
        syncResetReason = latestResetReason;
        syncSeq++;
        syncWriter = networkingLocalPlayerID;
        lastAppliedSeq = syncSeq;
        lastAppliedWriter = networkingLocalPlayerID;
        isSerializeRequested = false;
    }

    /// <summary>Copies the synced snapshot into the working state (what Udon does before OnDeserialization).</summary>
    private void Deserialize()
    {
        uint pocketed = syncPocketed;
        for (int i = 0; i < NUMBER_OF_SIMULATED_BALLS; i++)
        {
            Vector2 p = syncPositions[i];
            currentBallPositions[i] = new Vector3(p.x, 0f, p.y);
            currentBallVelocities[i] = Vector3.zero;
            currentAngularVelocities[i] = Vector3.zero;
            ballsArePocketed[i] = (pocketed & (1u << i)) != 0;
        }
        currentBallVelocities[0] = syncCueVelocity;
        currentAngularVelocities[0] = syncCueAngularVelocity;

        uint flags = syncFlags;
        turnIsRunning = (flags & FlagTurnIsRunning) != 0;
        isPlayerAllowedToPlay = (flags & FlagPlayerAllowedToPlay) != 0;
        guideLineEnabled = (flags & FlagGuideLineEnabled) != 0;
        isTeam2Turn = (flags & FlagTeam2Turn) != 0;
        isFoul = (flags & FlagFoul) != 0;
        isGameOver = (flags & FlagGameOver) != 0;
        isOpen = (flags & FlagOpen) != 0;
        isTeam2Blue = (flags & FlagTeam2Blue) != 0;
        isGameInMenus = (flags & FlagGameInMenus) != 0;
        isTeam2Winner = (flags & FlagTeam2Winner) != 0;
        isTableLocked = (flags & FlagTableLocked) != 0;
        isTeams = (flags & FlagTeams) != 0;
        isRepositioningCueBall = (flags & FlagRepositioningCueBall) != 0;
        _isGameBreak = (flags & FlagGameBreak) != 0;
        gameWasReset = (flags & FlagGameWasReset) != 0;

        timerSecondsPerShot = syncTimer;
        gameID = syncGameID;
        turnID = syncTurnID;
        scores[0] = syncScores[0];
        scores[1] = syncScores[1];
        gameMode = syncGameMode;
        player1ID = syncPlayerIDs[0];
        player2ID = syncPlayerIDs[1];
        player3ID = syncPlayerIDs[2];
        player4ID = syncPlayerIDs[3];
        latestResetReason = syncResetReason;
    }

    /// <summary>
    /// The snapshot carries only the cue ball's motion: VRCBCE serializes when a shot starts (only the cue ball
    /// moves) or when the table has settled. A reset may come mid-shot, but then the game is back in the menus.
    /// </summary>
    private void CheckSnapshotIsAtRest()
    {
        if (isGameInMenus) return;
        for (int i = 1; i < NUMBER_OF_SIMULATED_BALLS; i++)
        {
            if (ballsArePocketed[i]) continue;
            if (currentBallVelocities[i] != Vector3.zero || currentAngularVelocities[i] != Vector3.zero)
                Debug.LogError($"[Billiards] {name}: snapshot sent while ball {i} still moves; remote tables will diverge.");
        }
        if (Mathf.Abs(currentBallPositions[0].y) > 0.0001f)
            Debug.LogError($"[Billiards] {name}: snapshot sent with the cue ball {currentBallPositions[0].y:0.0000} m off the cloth.");
    }

    public override void OnDeserialization()
    {
        // A snapshot is its (seq, writer) pair: two players who act within the ownership handover both write seq N+1,
        // and the one whose write lost must still apply the winner's. While this client's own writes wait for
        // ownership (SetOwner's pending overlay) reads return them, so they match here and nothing is applied.
        if (syncSeq == lastAppliedSeq && syncWriter == lastAppliedWriter) return;
        lastAppliedSeq = syncSeq;
        lastAppliedWriter = syncWriter;

        // Another player's snapshot replaces what this client was about to send, and any shot it was simulating.
        isSerializeRequested = false;
        isSimulatedByUs = false;

        Deserialize();

        bool catchingUp = !hasRunSyncOnce;

        // A local simulation is running: read the update once the balls settle (VRCBCE). A late joiner has nothing to
        // wait for: it sets the table up now and simulates the running shot from the strike snapshot.
        if (turnIsRunning && !catchingUp)
        {
            isUpdateLocked = true;
            return;
        }

        isCatchingUp = catchingUp;
        ReadNetworkData();
        isCatchingUp = false;
    }

    public override void OnPlayerLeft(StageTimePlayer player)
    {
        if (player == null) return;
        int playerID = player.playerId;
        if (!IsTablePlayer(playerID)) return;

        if (!Networking.IsOwner(gameObject))
        {
            // VRChat gives a leaver's objects to the master before OnPlayerLeft. StageTime's master reclaims a script
            // object whose owner left a moment later, so the master acts now (OnOwnershipTransferred covers a master
            // that wasn't known yet).
            StageTimePlayer owner = Networking.GetOwner(gameObject);
            bool ownerLeft = owner == null || owner.playerId == playerID || !owner.IsValid();
            if (!ownerLeft || !Networking.IsMaster) return;
        }

        HandlePlayerLeft(playerID);
    }

    public override void OnOwnershipTransferred(StageTimePlayer player)
    {
        // This client now owns the table: clear a player who left while nobody handled it (the owner left and the
        // master's OnPlayerLeft ran before it knew it was the master).
        if (player == null || player.playerId != networkingLocalPlayerID) return;
        if (IsMissingPlayer(player1ID)) HandlePlayerLeft(player1ID);
        else if (IsMissingPlayer(player2ID)) HandlePlayerLeft(player2ID);
        else if (IsMissingPlayer(player3ID)) HandlePlayerLeft(player3ID);
        else if (IsMissingPlayer(player4ID)) HandlePlayerLeft(player4ID);
    }

    /// <summary>A PC player can put the headset on or take it off while the world runs: read VR again.</summary>
    public override void OnInputDeviceChanged()
    {
        StageTimePlayer localPlayer = Networking.LocalPlayer;
        isPlayerInVR = localPlayer != null && localPlayer.IsUserInVR();
    }

    /// <summary>VRCBCE OnPlayerLeft: a player in the menus loses their slot; a game in progress is reset.</summary>
    private void HandlePlayerLeft(int playerID)
    {
        if (isGameInMenus) RemovePlayerFromGame(playerID);
        else _Reset(ResetPlayerLeft);
    }

    private bool IsTablePlayer(int playerID) =>
        playerID > 0 && (playerID == player1ID || playerID == player2ID || playerID == player3ID || playerID == player4ID);

    /// <summary>The local player's slot (0-3) from the synced player ids, or -1 (VRCBCE kept a local copy).</summary>
    private int GetLocalSlot()
    {
        if (networkingLocalPlayerID <= 0) return -1;
        if (player1ID == networkingLocalPlayerID) return 0;
        if (player2ID == networkingLocalPlayerID) return 1;
        if (player3ID == networkingLocalPlayerID) return 2;
        if (player4ID == networkingLocalPlayerID) return 3;
        return -1;
    }

    private void TakeOwnership()
    {
        Networking.SetOwner(Networking.LocalPlayer, gameObject);
    }

    private void RefreshNetworkData(bool newIsTeam2Playing)
    {
        Log("RefreshNetworkData");
        isTeam2Turn = newIsTeam2Playing;
        TakeOwnership();
        isSerializeRequested = true; // VRCBCE: RequestSerialization(); LateUpdate writes the snapshot
        ReadNetworkData();
    }

    private void ReadNetworkData()
    {
        Log("ReadNetworkData");
        localPlayerID = GetLocalSlot();
        UpdateScores();

        if (marker != null) marker.SetActive(false);

        // VRCBCE checked the turn change before the game over, but a reset sets isTeam2Turn to false: a reset on team
        // 2's turn then ran as a turn change and never cleared the players or showed why. The game over goes first.
        // A late joiner in the menus sets up the last game's table instead (OnCatchUpInMenus).
        if (isCatchingUp && isGameInMenus) OnCatchUpInMenus();
        else if (gameID > oldGameID && !isGameInMenus) OnNewGameStarted();
        else if (!oldIsGameInMenus && isGameInMenus) OnRemoteGameOver();
        else if (isTeam2Turn != oldIsTeam2Turn) OnRemoteTurnChange();

        if (oldOpen && !isOpen) ApplyTableColour(isTeam2Turn);

        CopyGameStateToOldState();

        PushMenuState(isCatchingUp);
        // TODO(SDK): calls into a sibling script from the join-time OnDeserialization are dropped while that script
        // hasn't loaded yet; the menu shows the table's state again on the first Update.
        if (isCatchingUp) isMenuRepushPending = true;

        if (isGameInMenus)
        {
            int numberOfPlayers = 0;
            if (!isTableLocked)
            {
                if (player1ID != 0) numberOfPlayers++;
                if (player2ID != 0) numberOfPlayers++;
                if (player3ID != 0) numberOfPlayers++;
                if (player4ID != 0) numberOfPlayers++;
            }
            isGameModePractice = localPlayerID == 0 && numberOfPlayers == 1;
            hasRunSyncOnce = true;
            return;
        }

        if (gameMode == ModeKoreanCarom || gameMode == ModeJapaneseCarom) InitializePocketedStateKoreanJapaneseCarom();
        else if (gameMode == ModeThreeCushionCarom) InitializePocketedStateThreeCushionCarom();

        if (isPlayerAllowedToPlay) OnLocalTurnStart();
        else OnRemoteTurnStart();

        firstHitBallThisTurn = 0;
        secondBallHitThisTurn = 0;
        thirdBallHitThisTurn = 0;
        cushionsHitThisTurn = 0;

        hasRunSyncOnce = true;
    }

    /// <summary>
    /// Shows the table's state on the menu: the lock, reset or main menu, the settings and players, and (for a late
    /// joiner) how the last game ended.
    /// </summary>
    private void PushMenuState(bool withResult)
    {
        if (isTableLocked) poolMenu._EnableUnlockTableButton();
        else if (!isGameInMenus) poolMenu._EnableResetButton();
        else poolMenu._EnableMainMenu();

        poolMenu._UpdateMainMenuView(isTeams, isTeam2Turn, gameMode, timerSecondsPerShot, player1ID, player2ID, player3ID, player4ID, guideLineEnabled);

        if (!withResult || !isGameInMenus || !isGameOver) return;
        if (gameWasReset) poolMenu._GameWasReset(latestResetReason);
        else poolMenu._TeamWins(isTeam2Winner);
    }

    /// <summary>
    /// A late joiner whose first snapshot is in the menus: VRCBCE ran it as a game over (or a turn change), which
    /// cleared the synced players locally and left the starting rack where the last game's balls are. Lay out the
    /// last game's table from the snapshot instead (no sound, no player changes).
    /// </summary>
    private void OnCatchUpInMenus()
    {
        Log("OnCatchUpInMenus");
        isRepositioningCueBall = false;
        if (marker != null) marker.SetActive(false);
        if (marker9ball != null) marker9ball.SetActive(false);
        SetMarkerPickupable(false);
        GrantCueAccess();
        if (gameID == 0) return; // no game yet: the table shows its starting rack

        SetUpModeVisuals(true);
        if (isGameOver) ApplyTableColour(isTeam2Winner);
        WriteBallTransforms();
        PlaceSunkBallsIntoRestingPlace();
    }

    private void CopyGameStateToOldState()
    {
        oldOpen = isOpen;
        oldIsGameInMenus = isGameInMenus;
        oldGameID = gameID;
        oldIsTeam2Turn = isTeam2Turn;
        for (int i = 0; i < NUMBER_OF_SIMULATED_BALLS; i++) oldBallsArePocketed[i] = ballsArePocketed[i];
    }

    // ================================================================== turn flow

    private void OnRemoteTurnStart()
    {
        if (marker9ball != null) marker9ball.SetActive(false);
        isTimerRunning = false;
        isMadePoint = false;
        isMadeFoul = false;
        if (devhit != null) devhit.SetActive(false);
        if (guideline != null) guideline.SetActive(false);
    }

    private void OnLocalTurnStart()
    {
        isDesktopLocalTurn = IsLocalTurn();
        if (isDesktopLocalTurn) DesktopTurnSerial++; // VRCBCE resets desktopHitPoint

        if (gameMode == ModeNineBall)
        {
            int target = GetLowestNumberedBall(ballsArePocketed);
            if (marker9ball != null)
            {
                marker9ball.SetActive(true);
                marker9ball.transform.localPosition = currentBallPositions[target];
            }
            ApplyTableColour(isTeam2Turn);
        }

        if (!tableModelHasRails || !hasRunSyncOnce) PlaceSunkBallsIntoRestingPlace();

        if (timerSecondsPerShot > 0 && !isTimerRunning) ResetTimer();

        localSpacePositionOfCueTipLastFrame = tableSurface.InverseTransformPoint(cueTip.transform.position);
    }

    private bool IsLocalTurn() => (localPlayerID >= 0 && playerIsTeam2 == isTeam2Turn) || isGameModePractice;

    private void OnNewGameStarted()
    {
        OnRemoteNewGame();

        PlaceMarkerOnCueBall();
        if (isCatchingUp)
        {
            // Joined mid-game: the marker shows only while the snapshot says the cue ball is in hand.
            if (marker != null) marker.SetActive(isRepositioningCueBall && (gameMode == ModeEightBall || gameMode == ModeNineBall || isFoul));
            return;
        }
        if (IsLocalTurn())
        {
            Log("enabling marker because it is the start of the game and we are breaking");
            isRepositioningCueBall = true; // behind the head string (BallInHandMaxX)
            ballRigidbodies[0].isKinematic = true;
            ballRigidbodies[0].gameObject.layer = WalkthroughLayer;
            fallingBalls &= ~1u;
            TakeMarker();
        }
        if (gameMode == ModeEightBall || gameMode == ModeNineBall) marker.SetActive(true);
        SetMarkerPickupable(IsLocalTurn());
    }

    private void OnRemoteNewGame()
    {
        Log("OnRemoteNewGame");
        poolMenu._EnableResetButton();

        // A late joiner's first snapshot is a game in progress: keep its balls and scores, set up only the visuals.
        bool keepState = isCatchingUp;
        if (!keepState)
        {
            currentBallPositions[0] = new Vector3(-SPOT_POSITION_X, 0.0f, 0.0f);
            currentBallVelocities[0] = Vector3.zero;
        }

        SetUpModeVisuals(keepState);

        if (localPlayerID >= 0) playerIsTeam2 = localPlayerID % 2 == 1;

        tableMaterials[0].SetColor(uniformClothColour, pointerClothColour);

        ApplyTableColour(false);
        GrantCueAccess();

        if (hasRunSyncOnce)
        {
            introAnimTimer = introAnimationLength;
            if (introAnimTimer > 0.0f)
            {
                mainSrc.PlayOneShot(introSfx, 1.0f);
                shadowsFollowBalls = false;
                SendCustomEventDelayedSeconds(nameof(_ReEnableShadowConstraints), introAnimationLength);
            }
        }

        isTimerRunning = false;

        PlaceSunkBallsIntoRestingPlace();
        OnRemoteTurnChange();
    }

    /// <summary>The game mode's balls and textures; a fresh rack unless <paramref name="keepState"/> (the snapshot's balls).</summary>
    private void SetUpModeVisuals(bool keepState)
    {
        switch (gameMode)
        {
            case ModeEightBall:
                if (keepState) TeamColors();
                else Initialize8Ball();
                InitializeEightBallVisuals();
                break;
            case ModeNineBall:
                if (keepState) UsColors();
                else Initialize9Ball();
                InitializeNineBallVisuals();
                break;
            case ModeKoreanCarom:
            case ModeJapaneseCarom:
                if (keepState) SetFourBallColours();
                else Initialize4Ball();
                InitializeCaromVisuals();
                break;
            case ModeThreeCushionCarom:
                if (keepState) SetFourBallColours();
                else InitializeThreeCushionCarom();
                InitializeThreeCushionCaromVisuals();
                break;
        }
    }

    public void _ReEnableShadowConstraints()
    {
        shadowsFollowBalls = true;
    }

    private void OnRemoteTurnChange()
    {
        Log("OnRemoteTurnChange");
        ApplyTableColour(isTeam2Turn);
        mainSrc.PlayOneShot(newTurnSfx, 1.0f);
        hasFoulBeenPlayedThisTurn = false;
        isCueOutOfBounds = false;

        cueTip = cueTips[isTeam2Turn ? 1 : 0];

        if (IsCarom)
        {
            // Each player's cue ball shows as the white one on their turn (VRCBCE).
            SetCueBallMeshes(isTeam2Turn ? 1 : 0, isTeam2Turn ? 0 : 1);
        }
        else if (ballsArePocketed[0])
        {
            currentBallPositions[0] = Vector3.zero;
            currentBallVelocities[0] = Vector3.zero;
            currentAngularVelocities[0] = Vector3.zero;
            ballsArePocketed[0] = false;
        }

        if (isFoul && marker != null)
        {
            marker.SetActive(true);
            PlaceMarkerOnCueBall();
            isRepositioningCueBall = true; // anywhere on the table (BallInHandMaxX)
            ballRigidbodies[0].isKinematic = true;
            ballRigidbodies[0].gameObject.layer = WalkthroughLayer;
            fallingBalls &= ~1u;
            Log("Enabling marker - there was a foul last turn");
            bool ours = localPlayerID >= 0 && (playerIsTeam2 == isTeam2Turn || isGameModePractice);
            SetMarkerPickupable(ours);
            // VRCBCE "copes with a marker that might not be synced" by giving it to the table's owner. Here the player
            // with ball in hand takes it: they move it (and with it the cue ball) for everyone.
            if (ours) TakeMarker();
        }

        if (timerSecondsPerShot > 0) ResetTimer();
    }

    private void OnRemoteGameOver()
    {
        Log("OnRemoteGameOver");
        ApplyTableColour(isTeam2Winner);

        if (gameWasReset)
        {
            poolMenu._GameWasReset(latestResetReason);
        }
        else
        {
            poolMenu._TeamWins(isTeam2Winner);
            PlayAudioClip(winnerSfx);
        }

        if (marker9ball != null) marker9ball.SetActive(false);

        if (!tableModelHasRails || !hasRunSyncOnce) PlaceSunkBallsIntoRestingPlace();

        isRepositioningCueBall = false;
        if (marker != null) marker.SetActive(false);

        localPlayerID = -1;
        GrantCueAccess();
        CueRespawnSerial++; // VRCBCE: every cue _Respawn(true)
        SetMarkerPickupable(false);

        player1ID = 0;
        player2ID = 0;
        player3ID = 0;
        player4ID = 0;

        poolMenu._UpdateMainMenuView(isTeams, isTeam2Turn, gameMode, timerSecondsPerShot, player1ID, player2ID, player3ID, player4ID, guideLineEnabled);
        poolMenu._EnableMainMenu();
    }

    private void HandleEndOfTurn()
    {
        isSimulatedByUs = false;
        TakeOwnership();

        bool isCorrectBallSunk = false;
        bool isOpponentColourSunk = false;
        bool winCondition = false;
        bool foulCondition = ballsArePocketed[0];
        bool deferLossCondition = false;
        bool is8Sink = ballsArePocketed[1];
        int numberOfSunkBlues = 0;
        int numberOfSunkOranges = 0;
        int team = isTeam2Turn ? 1 : 0;

        switch (gameMode)
        {
            case ModeEightBall:
                HandleEightBallEndOfTurn(is8Sink, out numberOfSunkBlues, out numberOfSunkOranges, ref isCorrectBallSunk,
                    ref isOpponentColourSunk, ref foulCondition, out deferLossCondition, out winCondition);
                break;
            case ModeNineBall:
                HandleNineBallEndOfTurn(ref foulCondition, ref isCorrectBallSunk, out winCondition);
                break;
            case ModeKoreanCarom:
            case ModeJapaneseCarom:
                HandleCaromEndOfTurn();
                isCorrectBallSunk = isMadePoint;
                isOpponentColourSunk = isMadeFoul;
                winCondition = scores[team] >= scoreNeededToWinCarom;
                break;
            case ModeThreeCushionCarom:
                HandleThreeCushionCaromEndOfTurn();
                isCorrectBallSunk = isMadePoint;
                winCondition = scores[team] >= scoreNeededToWinCarom;
                break;
            default:
                return;
        }

        if (winCondition)
        {
            if (foulCondition) OnTurnOverGameWon(!isTeam2Turn, true);
            else OnTurnOverGameWon(isTeam2Turn, false);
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
            if (gameMode == ModeEightBall && isOpen && numberOfSunkBlues != numberOfSunkOranges)
            {
                isTeam2Blue = numberOfSunkBlues > numberOfSunkOranges ? isTeam2Turn : !isTeam2Turn;
                isOpen = false;
                ApplyTableColour(isTeam2Turn);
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
        Log("OnTurnOverGameWon");
        isGameInMenus = true;
        isTeam2Winner = newIsTeam2Winner;
        isFoul = causedByFoul;
        isGameOver = true;
        RefreshNetworkData(isTeam2Turn);
    }

    private void OnTurnOverFoul()
    {
        Log("OnTurnOverFoul");
        isFoul = true;
        isPlayerAllowedToPlay = true;
        turnID++;
        RefreshNetworkData(!isTeam2Turn);
    }

    private void _Reset(int reason)
    {
        isGameInMenus = true;
        isPlayerAllowedToPlay = false;
        turnIsRunning = false;
        isTeam2Turn = false;
        gameWasReset = true;
        isGameOver = true;
        latestResetReason = reason;
        RefreshNetworkData(false);
        Log(ToReasonString(reason));
    }

    private void RemovePlayerFromGame(int playerID)
    {
        // VRCBCE switched on slot numbers 0-3 here although it is passed a player id, so it never removed anyone.
        bool found = false;
        if (player1ID == playerID) { player1ID = 0; found = true; }
        if (player2ID == playerID) { player2ID = 0; found = true; }
        if (player3ID == playerID) { player3ID = 0; found = true; }
        if (player4ID == playerID) { player4ID = 0; found = true; }
        if (!found) return;
        TakeOwnership();
        RefreshNetworkData(false);
    }

    // VRCBCE pushed _AllowAccess / _DenyAccess to the cues in GrantCueAccess; each BilliardsCue reads this instead.
    private readonly bool[] cueAccess = new bool[2];

    /// <summary>
    /// Grants cue access to the local player (VRCBCE, on a new game and on game over): practice both cues, the team 1
    /// cue for players 1 and 3, the team 2 cue for players 2 and 4, none for spectators.
    /// </summary>
    private void GrantCueAccess()
    {
        Log("GrantCueAccess");
        bool playing = localPlayerID > -1;
        cueAccess[0] = playing && (isGameModePractice || !playerIsTeam2);
        cueAccess[1] = playing && (isGameModePractice || playerIsTeam2);
    }

    /// <summary>The local player may hold the cue of team <paramref name="team"/> (0 or 1).</summary>
    public bool IsCueAccessAllowed(int team) => team >= 0 && team < 2 && cueAccess[team];

    private void SetMarkerPickupable(bool pickupable)
    {
        if (markerPickup != null) markerPickup.pickupable = pickupable;
    }

    private bool IsMarkerHeld() => markerPickup != null && markerPickup.IsHeld;

    /// <summary>The player with ball in hand owns the marker, so its moves (held, or led by the cue ball) reach everyone.</summary>
    private void TakeMarker()
    {
        if (marker != null && !Networking.IsOwner(marker)) Networking.SetOwner(Networking.LocalPlayer, marker);
    }

    /// <summary>Puts the marker on the cue ball, in world space (the hand unparents a held pickup).</summary>
    private void PlaceMarkerOnCueBall()
    {
        markerTransform.SetPositionAndRotation(tableSurface.TransformPoint(currentBallPositions[0]), tableSurface.rotation);
    }

    // ================================================================== timer, intro, visuals

    private void ResetTimer()
    {
        if (timerSecondsPerShot > 0)
        {
            remainingTime = timerSecondsPerShot;
            isTimerRunning = true;
        }
        else isTimerRunning = false;
    }

    private void HandleTimerCountdown()
    {
        remainingTime -= Time.deltaTime;

        if (remainingTime < 0.0f)
        {
            isTimerRunning = false;
            // The player holding the shooting team's cue fouls the turn (VRCBCE). With no owner known (no cue held yet),
            // the master does, so a timed-out turn always ends.
            StageTimePlayer owner = Networking.GetOwner(playerTotems[isTeam2Turn ? 1 : 0]);
            bool isOurs = owner != null ? owner.playerId == networkingLocalPlayerID : Networking.IsMaster;
            if (isOurs)
            {
                TakeOwnership();
                OnTurnOverFoul();
            }
            else isPlayerAllowedToPlay = false;
        }
        else
        {
            isTimerShown = true;
            if (timerText != null) timerText.text = timerOutputFormat.Replace("{}", Mathf.Round(remainingTime).ToString());
            if (timerCountdown != null) timerCountdown.fillAmount = remainingTime / timerSecondsPerShot;
        }
    }

    private void HandleIntroAnimation()
    {
        introAnimTimer -= Time.deltaTime;
        if (introAnimTimer < 0.0f) introAnimTimer = 0.0f;

        for (int i = 0; i < NUMBER_OF_SIMULATED_BALLS; i++)
        {
            Transform ball = ballTransforms[i];
            Vector3 temp = ball.localPosition;
            float height = ball.position.y - ballShadowOffset;

            // The cue ball drops late.
            float atime = i == 0 ? Mathf.Clamp(introAnimTimer - 0.33f, 0.0f, 1.0f) : Mathf.Clamp(introAnimTimer - 0.84f - (i * 0.03f), 0.0f, 1.0f);
            float aitime = 1.0f - atime;
            temp.y = Mathf.Abs(Mathf.Cos(atime * 6.29f)) * atime * 0.5f;
            ball.localPosition = temp;

            Vector3 scale = new Vector3(aitime, aitime, aitime);
            ball.localScale = scale;

            Transform shadow = ballShadows[i];
            Vector3 position = ball.position;
            shadow.position = new Vector3(position.x, height, position.z);
            shadow.localScale = scale;

            Material material = shadowRenders[i].material;
            Color c = material.color;
            material.color = new Color(c.r, c.g, c.b, aitime);
        }
    }

    /// <summary>
    /// Ball in hand (VRCBCE): the cue ball follows the marker, clamped to the table and, on the break, to the kitchen
    /// (<see cref="BallInHandMaxX"/>). VRCBCE also snapped the marker onto the clamped ball every frame. StageTime moves
    /// a held pickup with the hand (on the holder's device) or the network (everywhere else), so only the player with
    /// ball in hand writes the marker, and only while nobody holds it: then the ball leads (the desktop view moves it,
    /// _DesktopMoveCueBall). Everyone else follows the synced marker. The marker is read in world space, because the
    /// hand unparents a held pickup.
    /// </summary>
    private void HandleRepositioningCueBall()
    {
        bool follow = IsMarkerHeld() || !IsLocalTurn();
        if (follow && (marker == null || !marker.activeSelf)) return; // no marker shown (carom): keep the snapshot's ball

        Vector3 temp = ClampToBallInHandArea(follow ? tableSurface.InverseTransformPoint(markerTransform.position) : currentBallPositions[0]);

        currentBallPositions[0] = temp;
        ballTransforms[0].localPosition = temp;

        if (!follow) PlaceMarkerOnCueBall();
    }

    /// <summary>
    /// The ball-in-hand area's +X limit: behind the head string on the break, the whole table after a foul. VRCBCE kept
    /// it in repoMaxX, set on the breaker's client only; this is derived from the synced state, so every client clamps
    /// the same.
    /// </summary>
    private float BallInHandMaxX => _isGameBreak && !isFoul ? -SPOT_POSITION_X : tableWidth;

    private Vector3 ClampToBallInHandArea(Vector3 temp)
    {
        temp.x = Mathf.Clamp(temp.x, -tableWidth, BallInHandMaxX);
        temp.z = Mathf.Clamp(temp.z, -tableHeight, tableHeight);
        temp.y = 0.0f;
        return temp;
    }

    private void HandleGuidelinesAndAimMarkers(Vector3 copyOfLocalSpacePositionOfCueTip, Vector3 cueballPosition)
    {
        cueLocalForwardDirection = tableSurface.InverseTransformVector(cueTip.transform.forward);

        if (devhit != null) devhit.SetActive(false);
        if (guideline != null) guideline.SetActive(false);

        if (!IsIntersectingWithSphere(copyOfLocalSpacePositionOfCueTip, cueLocalForwardDirection, cueballPosition)) return;

        if (guideLineEnabled && guideline != null) guideline.SetActive(true);

        if (devhit != null)
        {
            devhit.SetActive(true);
            devhit.transform.localPosition = raySphereOutput;
        }

        cueArmedShotDirection = cueLocalForwardDirection;
        Vector3 shotVector = (cueballPosition - raySphereOutput) * 0.1f;
        cueArmedShotDirection += shotVector.normalized / 10;
        cueFDir = Mathf.Atan2(shotVector.z, shotVector.x);

        Transform line = guideline.transform;
        line.localPosition = currentBallPositions[0];
        line.localEulerAngles = new Vector3(0.0f, -cueFDir * Mathf.Rad2Deg, 0.0f);
        UpdateGuidelineLength();
    }

    /// <summary>
    /// VRCBCE's ShotGuideController: a ray along the guideline's +X (up to 2 m) against the table; the LineRenderer's
    /// second point goes to the hit and its end width narrows with distance. VRCBCE masked the ray to the table's layer
    /// (balls, rails); the prefab's objects are all on Default here, so the nearest hit on a ball or the table mesh
    /// counts and anything else (cues, grips, marker, players) is skipped.
    /// </summary>
    private void UpdateGuidelineLength()
    {
        if (guidelineLine == null) return;

        Transform line = guideline.transform;
        int count = STPhysics.RaycastAll(line.position, line.TransformDirection(Vector3.right), GuidelineMaxLength, STPhysics.DefaultLayers, false);
        float nearest = FloatMax;
        for (int i = 0; i < count; i++)
        {
            STRaycastHit hit = STPhysics.GetHit(i);
            if (hit == null || hit.transform == null || hit.distance >= nearest) continue;
            if (IsGuidelineBlocker(hit.transform)) nearest = hit.distance;
        }

        if (nearest <= GuidelineMaxLength)
        {
            guidelineLine.SetPosition(1, new Vector3(nearest, 0f, 0f));
            guidelineLine.endWidth = Mathf.Lerp(guidelineLine.startWidth, 0f, Mathf.InverseLerp(0f, GuidelineMaxLength, nearest));
        }
        else
        {
            guidelineLine.SetPosition(1, new Vector3(GuidelineMaxLength, 0f, 0f));
            guidelineLine.endWidth = 0f;
        }
    }

    private bool IsGuidelineBlocker(Transform hit)
    {
        if (tableMeshRoot != null && hit.IsChildOf(tableMeshRoot)) return true;
        for (int i = 1; i < NUMBER_OF_SIMULATED_BALLS; i++)
        {
            if (hit == ballTransforms[i]) return true;
        }
        return false;
    }

    /// <summary>VRCBCE sets ball 0 / ball 9's meshes: carom modes swap the white and yellow cue balls each turn.</summary>
    private void SetCueBallMeshes(int cueBallMesh, int nineBallMesh)
    {
        if (cueballMeshes == null || cueballMeshes.Length < 2) return;
        if (cueBallFilter != null) cueBallFilter.sharedMesh = cueballMeshes[cueBallMesh];
        if (nineBallFilter != null) nineBallFilter.sharedMesh = cueballMeshes[nineBallMesh];
    }

    /// <summary>8-ball and 9-ball undo the carom swap: the cue ball and the 9-ball get their own meshes back (VRCBCE).</summary>
    private void ResetCueBallMeshes()
    {
        if (cueBallFilter != null && cueballMeshes != null && cueballMeshes.Length > 0) cueBallFilter.sharedMesh = cueballMeshes[0];
        if (nineBallFilter != null && nineBall != null) nineBallFilter.sharedMesh = nineBall;
    }

    private void TeamColors()
    {
        ballColors[0] = Color.white;
        ballColors[1] = Color.black;
        for (int i = 2; i < 9; i++) ballColors[i] = tableBlue;
        for (int i = 9; i < NUMBER_OF_SIMULATED_BALLS; i++) ballColors[i] = tableOrange;
    }

    private void UsColors()
    {
        ballColors[0] = Color.white;
        ballColors[1] = Color.black;
        ballColors[2] = Color.yellow;
        ballColors[3] = Color.blue;
        ballColors[4] = Color.red;
        ballColors[5] = Color.magenta;
        ballColors[6] = new Color(1, 0.6f, 0, 1);
        ballColors[7] = Color.green;
        ballColors[8] = new Color(0.59f, 0.29f, 0, 1);
        ballColors[9] = Color.yellow;
        ballColors[10] = Color.blue;
        ballColors[11] = Color.red;
        ballColors[12] = Color.magenta;
        ballColors[13] = new Color(1, 0.6f, 0, 1);
        ballColors[14] = Color.green;
        ballColors[15] = new Color(0.59f, 0.29f, 0, 1);
    }

    private void SetFourBallColours()
    {
        ballColors[0] = Color.white;
        ballColors[9] = Color.yellow;
        ballColors[2] = Color.red;
        ballColors[3] = Color.red;
    }

    private void ApplyTableColour(bool isTeam2Color)
    {
        switch (gameMode)
        {
            case ModeEightBall: ApplyEightBallTableColour(isTeam2Color); break;
            case ModeNineBall: ApplyNineBallTableColour(isTeam2Color); break;
            default: ApplyCaromTableColour(); break;
        }

        int active = isTeam2Turn ? 1 : 0;
        for (int i = 0; i < gripMaterials.Length; i++)
            gripMaterials[i].SetColor(uniformMarkerColour, i % 2 == active ? gripColourActive : gripColourInactive);
        // ballCustomColours (colour-mask ball shader) is off on the M.O.O.N table and not ported.
    }

    private void SetBallTexture(Texture texture)
    {
        for (int i = 0; i < ballRenderers.Length; i++) ballRenderers[i].material.SetTexture(uniformBallTexture, texture);
    }

    private void SetBallsActive(int firstInclusive, int lastInclusive, bool active)
    {
        for (int i = firstInclusive; i <= lastInclusive; i++)
        {
            if (ballTransforms[i] != null) ballTransforms[i].gameObject.SetActive(active);
            if (ballShadows[i] != null) ballShadows[i].gameObject.SetActive(active);
        }
    }

    private void PlaceSunkBallsIntoRestingPlace()
    {
        int numberOfSunkBalls = 0;
        Vector3 localPosition = sunkBallsPositionRoot.localPosition;
        fallingBalls = 0; // every ball is kinematic again below
        shadowsDirty = true;
        for (int i = 0; i < NUMBER_OF_SIMULATED_BALLS; i++)
        {
            ballRigidbodies[i].isKinematic = true;
            if (i == 0) ballRigidbodies[0].gameObject.layer = WalkthroughLayer;
            if (!ballsArePocketed[i]) continue;
            ballTransforms[i].localPosition = new Vector3(localPosition.x + numberOfSunkBalls * ballDiameter, localPosition.y, localPosition.z);
            numberOfSunkBalls++;
        }
    }

    private static int GetLowestNumberedBall(bool[] balls)
    {
        // order in ballsArePocketed is assumed to be [c812345679]
        for (int i = 2; i < 9; i++)
        {
            if (!balls[i]) return i;
        }
        if (!balls[1]) return 1;
        return !balls[9] ? 9 : 0;
    }

    private void UpdateScores()
    {
        switch (gameMode)
        {
            case ModeEightBall: ReportEightBallScore(); return;
            case ModeNineBall: ReportNineBallScore(); return;
            default: ReportFourBallScore(); return;
        }
    }

    private static string ToReasonString(int reason)
    {
        switch (reason)
        {
            case ResetInvalidState: return "The table was in an invalid state and has been reset";
            case ResetPlayerLeft: return "A player left, so the table was reset.";
            case ResetInstanceOwner: return "The instance owner reset the table.";
            case ResetPlayer: return "A player has reset the table";
            default: return "No reason";
        }
    }

    // ================================================================== effects

    private void HandleBallSunk(bool isSuccess)
    {
        mainSrc.PlayOneShot(sinkSfx, 1.0f);
        if (isSuccess) HandleSuccessEffects();
        else HandleFoulEffects();
    }

    private void HandleSuccessEffects()
    {
        tableCurrentColour *= 1.9f;
        PlayAudioClip(successSfx);
    }

    private void HandleFoulEffects()
    {
        if (hasFoulBeenPlayedThisTurn) return;
        hasFoulBeenPlayedThisTurn = true;
        tableCurrentColour = pointerColourErr;
        PlayAudioClip(foulSfx);
    }

    private void HandleBallCollision(int ballID, int otherBallID, Vector3 reflection)
    {
        if (currentBallVelocities[ballID].sqrMagnitude > 0 && currentBallVelocities[otherBallID].sqrMagnitude > 0)
        {
            ballPoolTransforms[ballID].position = ballTransforms[ballID].position;
            ballPool[ballID].PlayOneShot(hitsSfx[Random.Range(0, hitsSfx.Length - 1)], Mathf.Clamp01(currentBallVelocities[ballID].magnitude * reflection.magnitude));
        }

        if (ballID != 0) return;

        switch (gameMode)
        {
            case ModeEightBall:
                if (firstHitBallThisTurn == 0)
                {
                    firstHitBallThisTurn = otherBallID;
                    if (IsFirstEightBallHitFoul(firstHitBallThisTurn, GetNumberOfSunkBlues(), GetNumberOfSunkOranges())) HandleFoulEffects();
                }
                break;
            case ModeNineBall:
                if (firstHitBallThisTurn == 0) firstHitBallThisTurn = otherBallID;
                break;
            case ModeKoreanCarom:
                HandleKorean4BallScoring(otherBallID);
                break;
            case ModeJapaneseCarom:
                HandleJapanese4BallScoring(otherBallID);
                break;
            case ModeThreeCushionCarom:
                HandleThreeCushionCaromScoring(otherBallID);
                break;
        }
    }

    private void PlayAudioClip(AudioClip clip)
    {
        if (clip == null) return;
        mainSrc.PlayOneShot(clip);
    }

    // ================================================================== physics (VRCBCE PoolStateManager.cs)

    private void CalculateTableCollisionConstants()
    {
        BALL_DIAMETER_SQUARED_MINUS_EPSILON = Mathf.Pow(ballDiameter, 2) - 0.0002f;
        ballRadius = ballDiameter / 2;
        ONE_OVER_BALL_RADIUS = 1 / (ballDiameter / 2);
        BALL_DIAMETER_SQUARED = Mathf.Pow(ballDiameter, 2);
        BALL_RADIUS_SQUARED = Mathf.Pow(ballDiameter / 2, 2);
        POCKET_INNER_RADIUS_SQUARED = Mathf.Pow(pocketInnerRadius, 2);

        tableWidthMinusHeight = tableWidth - tableHeight;

        vA.x = pocketOuterRadius * 0.92f;
        vA.z = tableHeight;
        vB.x = tableWidth - pocketOuterRadius;
        vB.z = tableHeight;
        vC.x = tableWidth;
        vC.z = tableHeight - pocketOuterRadius;
        vD.x = vA.x - 0.016f;
        vD.z = vA.z + 0.060f;

        vX = vD + Vector3.forward;
        vW = vC;
        vW.z = 0.0f;
        vY = vB;
        vY.x += 1.0f;
        vY.z += 1.0f;
        vZ = vC;
        vZ.x += 1.0f;
        vZ.z += 1.0f;

        vAvD = vD - vA;
        vAvD = vAvD.normalized;
        vAvDNormal.x = -vAvD.z;
        vAvDNormal.z = vAvD.x;

        vBvY = vB - vY;
        vBvY = vBvY.normalized;
        vBvYNormal.x = -vBvY.z;
        vBvYNormal.z = vBvY.x;

        vCvZNormal = -vBvYNormal;

        pN = vA;
        pN.z -= ballRadius;
        pL = vD + vAvDNormal * ballRadius;
        pK = vD;
        pK.x -= ballRadius;
        pO = vB;
        pO.z -= ballRadius;
        pP = vB + vBvYNormal * ballRadius;
        pQ = vC + vCvZNormal * ballRadius;
        pR = vC;
        pR.x -= ballRadius;
        pT = vX;
        pT.x -= ballRadius;
        pS = vW;
        pS.x -= ballRadius;
    }

    /// <summary>VR cue strike detection (VRCBCE AimAndHitCueBall); armed by the cue in M5.</summary>
    private Vector3 AimAndHitCueBall(Vector3 copyOfLocalSpacePositionOfCueTip, Vector3 cueballPosition)
    {
        float sweepTimeBall = Vector3.Dot(cueballPosition - localSpacePositionOfCueTipLastFrame, cueLocalForwardDirection);

        if (sweepTimeBall > 0.0f && sweepTimeBall < (localSpacePositionOfCueTipLastFrame - copyOfLocalSpacePositionOfCueTip).magnitude)
            copyOfLocalSpacePositionOfCueTip = localSpacePositionOfCueTipLastFrame + cueLocalForwardDirection * sweepTimeBall;

        if ((copyOfLocalSpacePositionOfCueTip - cueballPosition).sqrMagnitude < BALL_RADIUS_SQUARED)
        {
            // The tip moved this far since last frame. VRCBCE divides by Time.fixedDeltaTime, which VRChat ties to the
            // headset's refresh rate (1/72-1/120 s), so it equals the frame time there. StageTime keeps the fixed step
            // at 0.02 s, which would make every VR shot 1.4-2.4x too weak, so divide by the time of the frame in which
            // the tip moved (the cue moves it in LateUpdate, after last frame's Update read it). At a steady frame rate
            // that is VRCBCE's speed; across a hitch the travel isn't divided by the wrong frame's time.
            Vector3 force = copyOfLocalSpacePositionOfCueTip - localSpacePositionOfCueTipLastFrame;
            float dt = cueTipTravelTime > 0f ? cueTipTravelTime : Time.deltaTime;
            float speed = dt > 0f ? Mathf.Min(force.magnitude / dt, MaxCueStrikeSpeed) : 0f;
            HitBallWithCue(cueTip.transform.forward, speed);
        }

        return copyOfLocalSpacePositionOfCueTip;
    }

    /// <summary>
    /// Cue strike (VRCBCE 1.6, after Alciatore): spin from the strike offset, squirt, and jump only when the cue
    /// drives down hard enough. <paramref name="shotDirection"/> is world space; the impact point is
    /// <see cref="raySphereOutput"/> in table space. VRCBCE used the world up vector here; table-local up is the same
    /// for an upright table and stays right for a rotated one.
    /// </summary>
    private void HitBallWithCue(Vector3 shotDirection, float velocity)
    {
        Vector3 q = tableSurface.InverseTransformDirection(shotDirection);
        Vector3 o = currentBallPositions[0]; // VRCBCE: ballTransforms[0].localPosition (the same while aiming)
        Vector3 up = Vector3.up;

        Vector3 j = -Vector3.ProjectOnPlane(q, up);
        Vector3 i = Vector3.Cross(j, up);

        // Plane jkPlane = new Plane(i, o); a = jkPlane.GetDistanceToPoint(Q)
        Vector3 iNormal = i.normalized;
        Vector3 Q = raySphereOutput;
        float a = Vector3.Dot(iNormal, Q) - Vector3.Dot(iNormal, o);
        float b = Q.y - o.y;
        float c = Mathf.Sqrt(Mathf.Max(0, Mathf.Pow(ballRadius, 2) - Mathf.Pow(a, 2) - Mathf.Pow(b, 2)));

        float adj = Mathf.Sqrt(Mathf.Pow(q.x, 2) + Mathf.Pow(q.z, 2));
        float opp = q.y;
        float theta = -Mathf.Atan(opp / adj);
        float cosTheta = Mathf.Cos(theta);
        float sinTheta = Mathf.Sin(theta);

        float f = 2 * MASS_OF_BALL * velocity / (1 + MASS_OF_BALL / CUE_MASS + 5 / (2 * ballRadius) *
            (Mathf.Pow(a, 2) + Mathf.Pow(b, 2) * Mathf.Pow(cosTheta, 2) + Mathf.Pow(c, 2) * Mathf.Pow(sinTheta, 2) -
             2 * b * c * cosTheta * sinTheta));

        float I = 2f / 5f * MASS_OF_BALL * Mathf.Pow(ballRadius, 2);
        Vector3 v = new Vector3(0, -f / MASS_OF_BALL * cosTheta, -f / MASS_OF_BALL * sinTheta);
        Vector3 w = 1 / I * new Vector3(-c * f * sinTheta + b * f * cosTheta, a * f * sinTheta, -a * f * cosTheta);
        w.x = -w.x;

        float alpha = -Mathf.Atan(
            (5f / 2f * a / ballRadius * Mathf.Sqrt(Mathf.Max(0, 1f - Mathf.Pow(a / ballRadius, 2)))) /
            (1 + MASS_OF_BALL / m_e + 5f / 2f * (1f - Mathf.Pow(a / ballRadius, 2)))
        ) * 180 / Mathf.PI;

        v = new Vector3(-v.x, v.z, -v.y);
        w = new Vector3(w.x, -w.z, w.y);

        if (v.y > 0)
        {
            v.y = 0; // no scooping
        }
        else if (v.y < 0)
        {
            // the ball must not be under the cue after one time step
            float k_MIN_HORIZONTAL_VEL = (ballRadius - c) / TIME_PER_STEP;
            if (v.z < k_MIN_HORIZONTAL_VEL) v.y = 0; // not enough strength to be a jump shot
            else v.y = -v.y * 0.35f;                // the table eats most of it
        }

        Quaternion r = Quaternion.FromToRotation(Vector3.back, j);
        v = r * v;
        w = r * w;

        v = Quaternion.AngleAxis(alpha, up) * v; // squirt

        currentBallVelocities[0] = v;
        currentAngularVelocities[0] = w;

        HandleCueBallHit();
    }

    private bool IsIntersectingWithSphere(Vector3 start, Vector3 dir, Vector3 sphere)
    {
        Vector3 nrm = dir.normalized;
        Vector3 h = sphere - start;
        float lf = Vector3.Dot(nrm, h);
        float s = BALL_RADIUS_SQUARED - Vector3.Dot(h, h) + (lf * lf);
        if (s < 0.0f) return false;

        s = Mathf.Sqrt(s);
        if (lf < s)
        {
            if (lf + s >= 0) s = -s;
            else return false;
        }

        raySphereOutput = start + (nrm * (lf - s));
        return true;
    }

    /// <summary>Is the cue ball touching another ball?</summary>
    private bool IsCueContacting()
    {
        Vector3 cue = currentBallPositions[0];
        switch (gameMode)
        {
            case ModeEightBall:
                for (int i = 1; i < NUMBER_OF_SIMULATED_BALLS; i++)
                {
                    if (ballsArePocketed[i]) continue;
                    if ((cue - currentBallPositions[i]).sqrMagnitude < BALL_DIAMETER_SQUARED) return true;
                }
                return false;
            case ModeNineBall:
                for (int i = 1; i <= 9; i++)
                {
                    if (ballsArePocketed[i]) continue;
                    if ((cue - currentBallPositions[i]).sqrMagnitude < BALL_DIAMETER_SQUARED) return true;
                }
                return false;
            case ModeKoreanCarom:
            case ModeJapaneseCarom:
                return (cue - currentBallPositions[9]).sqrMagnitude < BALL_DIAMETER_SQUARED
                       || (cue - currentBallPositions[2]).sqrMagnitude < BALL_DIAMETER_SQUARED
                       || (cue - currentBallPositions[3]).sqrMagnitude < BALL_DIAMETER_SQUARED;
            case ModeThreeCushionCarom:
                return (cue - currentBallPositions[9]).sqrMagnitude < BALL_DIAMETER_SQUARED
                       || (cue - currentBallPositions[2]).sqrMagnitude < BALL_DIAMETER_SQUARED;
        }
        return false;
    }

    private void AdvancePhysicsStep()
    {
        bool ballsMoving = false;
        System.Array.Clear(moved, 0, NUMBER_OF_SIMULATED_BALLS); // VRCBCE allocates new bool[16] per step

        if (IsCueInPlay)
        {
            Vector3 cue = currentBallPositions[0];
            if (cue.y < 0)
            {
                Vector3 cueV = currentBallVelocities[0];
                cue.y = -cue.y * 0.35f; // bounce with restitution
                cueV.y = -cueV.y * 0.35f;
                if (cueV.y < 0.0025f) // nullify small bounces
                {
                    cue.y = 0;
                    cueV.y = 0;
                }
                currentBallPositions[0] = cue;
                currentBallVelocities[0] = cueV;
            }

            Vector3 deltaPos = CalculateCueBallDeltaPosition();
            currentBallPositions[0] = currentBallPositions[0] + deltaPos;
            moved[0] = deltaPos != Vector3.zero;

            ballsMoving |= StepOneBall(0);
        }

        for (int i = 1; i < NUMBER_OF_SIMULATED_BALLS; i++)
        {
            if (ballsArePocketed[i]) continue;

            Vector3 v = currentBallVelocities[i];
            v.y = 0;
            currentBallVelocities[i] = v;
            Vector3 p = currentBallPositions[i];
            p.y = 0;

            Vector3 deltaPos = v * TIME_PER_STEP;
            currentBallPositions[i] = p + deltaPos;
            moved[i] = deltaPos != Vector3.zero;

            ballsMoving |= StepOneBall(i);
        }

        // Has the simulation settled?
        if (!ballsMoving && turnIsRunning && !_preventEndOfTurn)
        {
            turnIsRunning = false;

            // Only the client that took the shot runs the rules.
            if (isSimulatedByUs) HandleEndOfTurn();

            // Was a network update held back?
            if (!isUpdateLocked) return;
            isUpdateLocked = false;
            ReadNetworkData();
            return;
        }

        if (IsCueInPlay)
        {
            Vector3 cue = currentBallPositions[0];
            if (cue.y > ballRadius && (Mathf.Abs(cue.x) > tableWidth + 0.0001f || Mathf.Abs(cue.z) > tableHeight + 0.0001f))
                HandleCueBallOffTable();
        }

        switch (gameMode)
        {
            case ModeEightBall:
            case ModeNineBall:
                if (moved[0] && IsCueInPlay) CalculatePoolBallPhysics(0);
                for (int i = 1; i < NUMBER_OF_SIMULATED_BALLS; i++)
                {
                    if (moved[i] && !ballsArePocketed[i]) CalculatePoolBallPhysics(i);
                }
                if (moved[0] && IsCueInPlay) CheckIfBallsArePocketed(0);
                for (int i = 1; i < NUMBER_OF_SIMULATED_BALLS; i++)
                {
                    if (moved[i] && !ballsArePocketed[i]) CheckIfBallsArePocketed(i);
                }
                break;
            case ModeKoreanCarom:
            case ModeJapaneseCarom:
                if (moved[0] && IsCueInPlay) CalculateCaromBallPhysics(0);
                if (moved[9]) CalculateCaromBallPhysics(9);
                if (moved[2]) CalculateCaromBallPhysics(2);
                if (moved[3]) CalculateCaromBallPhysics(3);
                break;
            case ModeThreeCushionCarom:
                if (moved[0] && IsCueInPlay) CalculateCaromBallPhysics(0);
                if (moved[9]) CalculateCaromBallPhysics(9);
                if (moved[2]) CalculateCaromBallPhysics(2);
                break;
        }
    }

    private Vector3 CalculateCueBallDeltaPosition()
    {
        if (!IsCueInPlay) return Vector3.zero;

        Vector3 cueV = currentBallVelocities[0];
        Vector3 cue = currentBallPositions[0];
        Vector3 originalDelta = cueV * TIME_PER_STEP;
        Vector3 norm = cueV.normalized;

        float minlf = FloatMax;
        int minid = 0;
        float mins = 0;

        for (int i = 1; i < NUMBER_OF_SIMULATED_BALLS; i++)
        {
            if (ballsArePocketed[i]) continue;

            Vector3 h = currentBallPositions[i] - cue;
            float lf = Vector3.Dot(norm, h);
            if (lf < 0f) continue;

            float s = BALL_DIAMETER_SQUARED_MINUS_EPSILON - Vector3.Dot(h, h) + lf * lf;
            if (s < 0.0f) continue;
            if (!(lf < minlf)) continue;

            minlf = lf;
            minid = i;
            mins = s;
        }

        if (minid <= 0) return originalDelta;

        float nmag = minlf - Mathf.Sqrt(mins);
        if (nmag * nmag < originalDelta.sqrMagnitude) return norm * nmag;
        return originalDelta;
    }

    private bool StepOneBall(int id)
    {
        bool isBallMoving = false;

        if (currentBallVelocities[id] != Vector3.zero || currentAngularVelocities[id] != Vector3.zero)
            isBallMoving = UpdateVelocity(id);

        moved[id] |= isBallMoving;

        // A ball at rest can still be hit by a moving one.
        for (int i = id + 1; i < NUMBER_OF_SIMULATED_BALLS; i++)
        {
            if (ballsArePocketed[i]) continue;

            Vector3 delta = currentBallPositions[i] - currentBallPositions[id];
            float dist = delta.sqrMagnitude;
            if (!(dist < BALL_DIAMETER_SQUARED)) continue;

            dist = Mathf.Sqrt(dist);
            Vector3 normal = delta / dist;

            // static resolution
            Vector3 res = (ballDiameter - dist) * normal;
            currentBallPositions[i] = currentBallPositions[i] + res;
            currentBallPositions[id] = currentBallPositions[id] - res;
            moved[i] = true;
            moved[id] = true;

            Vector3 velocityDelta = currentBallVelocities[id] - currentBallVelocities[i];
            float dot = Vector3.Dot(velocityDelta, normal);

            // dynamic resolution (Cr is assumed to be (1)+1.0)
            Vector3 reflection = normal * dot;
            currentBallVelocities[id] = currentBallVelocities[id] - reflection;
            currentBallVelocities[i] = currentBallVelocities[i] + reflection;

            HandleBallCollision(id, i, reflection);
        }

        return isBallMoving;
    }

    /// <summary>Rolling and slipping friction (VRCBCE 1.5.0, baked constants for the 12.5 ms step).</summary>
    private bool UpdateVelocity(int id)
    {
        bool ballMoving = false;

        Vector3 V = currentBallVelocities[id];
        Vector3 VwithoutY = new Vector3(V.x, 0, V.z);
        Vector3 W = currentAngularVelocities[id];
        float y = currentBallPositions[id].y;

        if (y < 0.001)
        {
            // Relative contact velocity of ball and table
            Vector3 cv = VwithoutY + Vector3.Cross(CONTACT_POINT, W);
            float cvMagnitude = cv.magnitude;

            if (cvMagnitude <= 0.1f) // rolling
            {
                V += -0.00122583125f * VwithoutY.normalized;

                W.x = -V.z * ONE_OVER_BALL_RADIUS;
                if (0.3f > Mathf.Abs(W.y)) W.y = 0.0f;
                else W.y -= Mathf.Sign(W.y) * 0.3f;
                W.z = V.x * ONE_OVER_BALL_RADIUS;

                if (V.sqrMagnitude < 0.0001f && W.magnitude < 0.04f) // stopping
                {
                    W = Vector3.zero;
                    V = Vector3.zero;
                }
                else ballMoving = true;
            }
            else // slipping
            {
                Vector3 nv = cv / cvMagnitude;
                W += -2.04305208f * Vector3.Cross(Vector3.up, nv);
                V += -0.024516625f * nv;
                ballMoving = true;
            }
        }
        else ballMoving = true;

        if (y > 0) V.y -= EARTH_GRAVITY * TIME_PER_STEP; // gravity
        else V.y = 0;

        currentAngularVelocities[id] = W;
        currentBallVelocities[id] = V;

        // VRCBCE rotates about the root's world axis; the table surface's is the same axis in table space.
        ballTransforms[id].Rotate(tableSurface.TransformDirection(W.normalized), W.magnitude * TIME_PER_STEP * -Mathf.Rad2Deg, Space.World);

        return ballMoving;
    }

    /// <summary>Cushion collision: the Minkowski regions of one corner quadrant (VRCBCE).</summary>
    private void CalculatePoolBallPhysics(int id)
    {
        Vector3 nToVNormalized;
        Vector3 a_to_v;
        float dot;

        Vector3 ballUnderTest = currentBallPositions[id];
        signPos.x = Mathf.Sign(ballUnderTest.x);
        signPos.z = Mathf.Sign(ballUnderTest.z);
        ballUnderTest = Vector3.Scale(ballUnderTest, signPos);

        if (ballUnderTest.x > vA.x) // Major Regions
        {
            if (ballUnderTest.x > ballUnderTest.z + tableWidthMinusHeight) // Minor B
            {
                if (ballUnderTest.z < tableHeight - pocketOuterRadius)
                {
                    // Region H
                    if (ballUnderTest.x > tableWidth - ballRadius)
                    {
                        ballUnderTest.x = tableWidth - ballRadius;
                        ApplyCushionBounce(id, Vector3.Scale(vCvWNormal, signPos));
                    }
                }
                else
                {
                    a_to_v = ballUnderTest - vC;
                    if (Vector3.Dot(a_to_v, vBvY) > 0.0f)
                    {
                        // Region I ( VORONI )
                        if (a_to_v.magnitude < ballRadius)
                        {
                            nToVNormalized = a_to_v.normalized;
                            ballUnderTest = vC + nToVNormalized * ballRadius;
                            ApplyCushionBounce(id, Vector3.Scale(nToVNormalized, signPos));
                        }
                    }
                    else
                    {
                        // Region J
                        a_to_v = ballUnderTest - pQ;
                        if (Vector3.Dot(vCvZNormal, a_to_v) < 0.0f)
                        {
                            dot = Vector3.Dot(a_to_v, vBvY);
                            ballUnderTest = pQ + dot * vBvY;
                            ApplyCushionBounce(id, Vector3.Scale(vCvZNormal, signPos));
                        }
                    }
                }
            }
            else // Minor A
            {
                if (ballUnderTest.x < vB.x)
                {
                    // Region A
                    if (ballUnderTest.z > pN.z)
                    {
                        // Velocity based A->C delegation ( scuffed CCD )
                        a_to_v = ballUnderTest - vA;
                        Vector3 _V = Vector3.Scale(currentBallVelocities[id], signPos);
                        Vector3 V = new Vector3(-_V.z, 0.0f, _V.x);

                        if (ballUnderTest.z > vA.z)
                        {
                            if (Vector3.Dot(V, a_to_v) > 0.0f)
                            {
                                // Region C ( Delegated )
                                a_to_v = ballUnderTest - pL;
                                dot = Vector3.Dot(a_to_v, vAvD);
                                ballUnderTest = pL + dot * vAvD;
                                ApplyCushionBounce(id, Vector3.Scale(vAvDNormal, signPos));
                            }
                            else
                            {
                                ballUnderTest.z = pN.z;
                                ApplyCushionBounce(id, Vector3.Scale(vAvBNormal, signPos));
                            }
                        }
                        else
                        {
                            ballUnderTest.z = pN.z;
                            ApplyCushionBounce(id, Vector3.Scale(vAvBNormal, signPos));
                        }
                    }
                }
                else
                {
                    a_to_v = ballUnderTest - vB;
                    if (Vector3.Dot(a_to_v, vBvY) > 0.0f)
                    {
                        // Region F ( VERONI )
                        if (a_to_v.magnitude < ballRadius)
                        {
                            nToVNormalized = a_to_v.normalized;
                            ballUnderTest = vB + nToVNormalized * ballRadius;
                            ApplyCushionBounce(id, Vector3.Scale(nToVNormalized, signPos));
                        }
                    }
                    else
                    {
                        // Region G
                        a_to_v = ballUnderTest - pP;
                        if (Vector3.Dot(vBvYNormal, a_to_v) < 0.0f)
                        {
                            dot = Vector3.Dot(a_to_v, vBvY);
                            ballUnderTest = pP + dot * vBvY;
                            ApplyCushionBounce(id, Vector3.Scale(vBvYNormal, signPos));
                        }
                    }
                }
            }
        }
        else
        {
            a_to_v = ballUnderTest - vA;
            if (Vector3.Dot(a_to_v, vAvD) > 0.0f)
            {
                a_to_v = ballUnderTest - vD;
                if (Vector3.Dot(a_to_v, vAvD) > 0.0f)
                {
                    if (ballUnderTest.z > pK.z)
                    {
                        // Region E
                        if (ballUnderTest.x > pK.x)
                        {
                            ballUnderTest.x = pK.x;
                            ApplyCushionBounce(id, Vector3.Scale(vCvWNormal, signPos));
                        }
                    }
                    else
                    {
                        // Region D ( VORONI )
                        if (a_to_v.magnitude < ballRadius)
                        {
                            nToVNormalized = a_to_v.normalized;
                            ballUnderTest = vD + nToVNormalized * ballRadius;
                            ApplyCushionBounce(id, Vector3.Scale(nToVNormalized, signPos));
                        }
                    }
                }
                else
                {
                    // Region C
                    a_to_v = ballUnderTest - pL;
                    if (Vector3.Dot(vAvDNormal, a_to_v) < 0.0f)
                    {
                        dot = Vector3.Dot(a_to_v, vAvD);
                        ballUnderTest = pL + dot * vAvD;
                        ApplyCushionBounce(id, Vector3.Scale(vAvDNormal, signPos));
                    }
                }
            }
            else
            {
                // Region B ( VORONI )
                if (a_to_v.magnitude < ballRadius)
                {
                    nToVNormalized = a_to_v.normalized;
                    ballUnderTest = vA + nToVNormalized * ballRadius;
                    ApplyCushionBounce(id, Vector3.Scale(nToVNormalized, signPos));
                }
            }
        }

        currentBallPositions[id] = Vector3.Scale(ballUnderTest, signPos);
    }

    private void ApplyCushionBounce(int id, Vector3 n)
    {
        // Cushions can't reach a ball in the air.
        if (currentBallPositions[id].y > ballRadius) return;

        // Velocity going the same way as the normal means we tunnelled (corner vertices only).
        Vector3 currentBallVelocity = currentBallVelocities[id];
        if (Vector3.Dot(currentBallVelocity, n) > 0.0f) return;

        // Rotate V, W into the cushion's frame
        Quaternion rq = Quaternion.AngleAxis(Mathf.Atan2(-n.z, -n.x) * Mathf.Rad2Deg, Vector3.up);
        Quaternion rb = Quaternion.Inverse(rq);
        Vector3 V = rq * currentBallVelocity;
        Vector3 W = rq * currentAngularVelocities[id];

        Vector3 V1 = new Vector3(-V.x * F - 0.00240675711f * W.z, 0f,
            0.71428571428f * V.z + 0.00857142857f * (W.x * SIN_A - W.y * COS_A) - V.z);

        float s_x = V.x * SIN_A + W.z;
        float s_z = -V.z - W.y * COS_A + W.x * SIN_A;
        float k = s_z * 0.71428571428f;
        float c = V.x * COS_A;
        Vector3 W1 = new Vector3(k * SIN_A, k * COS_A, 15.625f * (-s_x * 0.04571428571f + c * 0.0546021744f));

        currentBallVelocities[id] = currentBallVelocities[id] + rb * V1;
        currentAngularVelocities[id] = currentAngularVelocities[id] + rb * W1;

        if (id == 0) cushionsHitThisTurn++;
    }

    private void CheckIfBallsArePocketed(int id)
    {
        Vector3 A = currentBallPositions[id];
        Vector3 absA = new Vector3(Mathf.Abs(A.x), A.y, Mathf.Abs(A.z));

        if ((absA - cornerPocket).sqrMagnitude < POCKET_INNER_RADIUS_SQUARED ||
            (absA - middlePocket).sqrMagnitude < POCKET_INNER_RADIUS_SQUARED ||
            absA.z > middlePocket.z ||
            absA.z > -absA.x + cornerPocket.x + cornerPocket.z)
        {
            TriggerPocketBall(id);
            currentBallVelocities[id] = Vector3.zero;
            currentAngularVelocities[id] = Vector3.zero;
        }
    }

    private void HandleCueBallOffTable()
    {
        Log("HandleCueBallOffTable");
        if (!IsCueInPlay) return; // only once

        isCueOutOfBounds = true;
        if (IsCarom) fourBallCueLeftTable = true;
        else ballsArePocketed[0] = true;

        HandleFoulEffects();

        // VFX: the ball flies off under Unity physics
        Rigidbody body = ballRigidbodies[0];
        body.gameObject.layer = DefaultLayer; // hits players while it flies (Walkthrough doesn't)
        body.isKinematic = false;
        fallingBalls |= 1u;
        body.linearVelocity = tableSurface.TransformVector(currentBallVelocities[0]);

        // VRCBCE's CueBallOffTableController: hold the end of the turn for 3 s while the ball flies.
        // The "bonk" when it hits a player is BilliardsCueBall (VRCBCE CueBallOffTableController.OnPlayerCollisionEnter).
        if (isCueBallDonking) return;
        isCueBallDonking = true;
        _preventEndOfTurn = true;
        SendCustomEventDelayedSeconds(nameof(_AllowEndOfTurn), 3);
    }

    public void _AllowEndOfTurn()
    {
        isCueBallDonking = false;
        _preventEndOfTurn = false;
    }

    private void TriggerPocketBall(int id)
    {
        currentBallPositions[id] = Vector3.zero;
        ballsArePocketed[id] = true;

        // isOpen is only false in 8-ball, so any ball sunk in 9-ball counts (VRCBCE).
        bool success = false;
        if (isOpen && id > 1) success = true;
        else if ((isTeam2Turn && isTeam2Blue || !isTeam2Turn && !isTeam2Blue) && id > 1 && id < 9) success = true;
        else if (id >= 9) success = true;

        HandleBallSunk(success);

        if (id == 0) isCueOutOfBounds = true;

        // VFX: the ball drops into the pocket under Unity physics
        Rigidbody body = ballRigidbodies[id];
        body.isKinematic = false;
        fallingBalls |= 1u << id;
        body.linearVelocity = tableSurface.TransformVector(currentBallVelocities[id]);
    }

    // ================================================================== 8-ball (VRCBCE PoolStateManager.EightBall.cs)

    private void Initialize8Ball()
    {
        for (int i = 0; i < NUMBER_OF_SIMULATED_BALLS; i++) ballsArePocketed[i] = false;

        for (int i = 0, k = 0; i < 5; i++)
        {
            for (int j = 0; j <= i; j++)
            {
                currentBallPositions[rackOrder8Ball[k++]] = new Vector3(
                    SPOT_POSITION_X + (i * BALL_PL_Y) + Random.Range(-RANDOMIZE_F, RANDOMIZE_F),
                    0.0f,
                    ((-i + (j * 2)) * BALL_PL_X) + Random.Range(-RANDOMIZE_F, RANDOMIZE_F));

                // VRCBCE clears index k after the increment (balls 1-15), so the cue ball keeps its spin.
                currentBallVelocities[k] = Vector3.zero;
                currentAngularVelocities[k] = Vector3.zero;
            }
        }

        TeamColors();
    }

    private void HandleEightBallEndOfTurn(bool is8Sink, out int numberOfSunkBlues, out int numberOfSunkOranges,
        ref bool isCorrectBallSunk, ref bool isOpponentColourSunk, ref bool foulCondition, out bool deferLossCondition,
        out bool winCondition)
    {
        bool isBlue = !isOpen && (isTeam2Turn && isTeam2Blue || !isTeam2Turn && !isTeam2Blue);

        numberOfSunkBlues = GetNumberOfSunkBlues();
        numberOfSunkOranges = GetNumberOfSunkOranges();
        bool isWrongHit = IsFirstEightBallHitFoul(firstHitBallThisTurn, numberOfSunkBlues, numberOfSunkOranges);

        for (int i = 2; i < NUMBER_OF_SIMULATED_BALLS; i++)
        {
            if (ballsArePocketed[i] == oldBallsArePocketed[i]) continue;

            if (isOpen) isCorrectBallSunk = true;
            else if (isBlue)
            {
                if (i > 1 && i < 9) isCorrectBallSunk = true;
                else isOpponentColourSunk = true;
            }
            else
            {
                if (i >= 9) isCorrectBallSunk = true;
                else isOpponentColourSunk = true;
            }
        }

        winCondition = isBlue ? numberOfSunkBlues == 7 && is8Sink : numberOfSunkOranges == 7 && is8Sink;

        if (isWrongHit)
        {
            Log("foul, wrong ball hit");
            foulCondition = true;
        }
        else if (firstHitBallThisTurn == 0)
        {
            Log("foul, no ball hit");
            foulCondition = true;
        }

        deferLossCondition = is8Sink;
    }

    private int GetNumberOfSunkOranges()
    {
        int num = 0;
        for (int i = 9; i < 16; i++)
        {
            if (ballsArePocketed[i]) num++;
        }
        return num;
    }

    private int GetNumberOfSunkBlues()
    {
        int num = 0;
        for (int i = 2; i < 9; i++)
        {
            if (ballsArePocketed[i]) num++;
        }
        return num;
    }

    private void ApplyEightBallTableColour(bool isTeam2Color)
    {
        if (!isOpen)
        {
            if (isTeam2Color)
            {
                if (isTeam2Blue)
                {
                    tableSrcColour = tableBlue;
                    cueMaterials[0].SetColor(uniformCueColour, tableOrange * 0.33f);
                    cueMaterials[1].SetColor(uniformCueColour, tableBlue);
                }
                else
                {
                    tableSrcColour = tableOrange;
                    cueMaterials[0].SetColor(uniformCueColour, tableBlue * 0.33f);
                    cueMaterials[1].SetColor(uniformCueColour, tableOrange);
                }
            }
            else
            {
                if (isTeam2Blue)
                {
                    tableSrcColour = tableOrange;
                    cueMaterials[0].SetColor(uniformCueColour, tableOrange);
                    cueMaterials[1].SetColor(uniformCueColour, tableBlue * 0.33f);
                }
                else
                {
                    tableSrcColour = tableBlue;
                    cueMaterials[0].SetColor(uniformCueColour, tableBlue);
                    cueMaterials[1].SetColor(uniformCueColour, tableOrange * 0.33f);
                }
            }
        }
        else
        {
            tableSrcColour = pointerColour2;
            cueMaterials[isTeam2Turn ? 1 : 0].SetColor(uniformCueColour, tableWhite);
            cueMaterials[isTeam2Turn ? 0 : 1].SetColor(uniformCueColour, tableBlack);
        }
    }

    private void InitializeEightBallVisuals()
    {
        pointerColourErr = tableRed;
        pointerColour2 = tableWhite;
        pointerColour0 = tableBlue;
        pointerColour1 = tableOrange;

        SetBallTexture(sets[0]);
        pointerClothColour = fabricGray;

        if (marker9ball != null) marker9ball.SetActive(false);
        if (pocketBlockers != null) pocketBlockers.SetActive(false);

        ResetCueBallMeshes();
        SetBallsActive(0, NUMBER_OF_SIMULATED_BALLS - 1, true);
    }

    private void ReportEightBallScore()
    {
        int sunkBlues = 0;
        int sunkOranges = 0;
        for (int i = 2; i < 9; i++)
        {
            if (ballsArePocketed[i]) sunkBlues++;
        }
        for (int i = 9; i < 16; i++)
        {
            if (ballsArePocketed[i]) sunkOranges++;
        }

        if (isGameInMenus && isTeam2Winner && ballsArePocketed[1])
        {
            if (isTeam2Blue) sunkBlues++;
            else sunkOranges++;
        }

        int teamAScore = isTeam2Blue ? sunkOranges : sunkBlues;
        int teamBScore = isTeam2Blue ? sunkBlues : sunkOranges;
        poolMenu._SetScore(false, teamAScore);
        poolMenu._SetScore(true, teamBScore);
    }

    private bool IsFirstEightBallHitFoul(int hitBallID, int numberOfSunkBlues, int numberOfSunkOranges)
    {
        if (isOpen) return hitBallID == 1;

        bool isBlue = isTeam2Turn && isTeam2Blue || !isTeam2Turn && !isTeam2Blue;
        bool winCondition = isBlue ? numberOfSunkBlues == 7 && ballsArePocketed[1] : numberOfSunkOranges == 7 && ballsArePocketed[1];

        // Even if you sunk black, if you hit the wrong ball first you still lose.
        if (winCondition) return hitBallID != 1;

        if (isBlue) return hitBallID < 2 || hitBallID > 8; // blues are 2-8
        return hitBallID < 9;                              // oranges are 9-15
    }

    // ================================================================== 9-ball (VRCBCE PoolStateManager.NineBall.cs)

    private void Initialize9Ball()
    {
        for (int i = 0; i < NUMBER_OF_SIMULATED_BALLS; i++) ballsArePocketed[i] = i >= 10;

        for (int i = 0, k = 0; i < 5; i++)
        {
            int rown = breakRows9ball[i];
            for (int j = 0; j <= rown; j++)
            {
                currentBallPositions[rackOrder9Ball[k++]] = new Vector3(
                    SPOT_POSITION_X + (i * BALL_PL_Y) + Random.Range(-RANDOMIZE_F, RANDOMIZE_F),
                    0.0f,
                    ((-rown + (j * 2)) * BALL_PL_X) + Random.Range(-RANDOMIZE_F, RANDOMIZE_F));

                currentBallVelocities[k] = Vector3.zero;
                currentAngularVelocities[k] = Vector3.zero;
            }
        }

        UsColors();
    }

    private void HandleNineBallEndOfTurn(ref bool foulCondition, ref bool isCorrectBallSunk, out bool winCondition)
    {
        // TODO (VRCBCE): rail contact requirements.
        foulCondition = foulCondition || GetLowestNumberedBall(oldBallsArePocketed) != firstHitBallThisTurn || firstHitBallThisTurn == 0;

        winCondition = ballsArePocketed[9]; // pocket the 9 at any time

        for (int i = 1; i < 10; i++)
        {
            if (ballsArePocketed[i] != oldBallsArePocketed[i]) isCorrectBallSunk = true;
        }
    }

    private void ApplyNineBallTableColour(bool isTeam2Color)
    {
        int target = GetLowestNumberedBall(ballsArePocketed);
        Color color = ballColors[target];
        cueMaterials[isTeam2Color ? 1 : 0].SetColor(uniformCueColour, color);
        cueMaterials[isTeam2Color ? 0 : 1].SetColor(uniformCueColour, tableBlack);
        tableSrcColour = color;
    }

    private void InitializeNineBallVisuals()
    {
        pointerColour0 = tableLightBlue;
        pointerColour1 = tableLightBlue;
        pointerColour2 = tableLightBlue;
        pointerColourErr = tableBlack; // no error effect
        pointerClothColour = fabricBlue;

        SetBallTexture(sets[3]);

        if (marker9ball != null) marker9ball.SetActive(true);
        if (pocketBlockers != null) pocketBlockers.SetActive(false);

        ResetCueBallMeshes();
        SetBallsActive(0, 9, true);
        SetBallsActive(10, NUMBER_OF_SIMULATED_BALLS - 1, false);
    }

    private void ReportNineBallScore()
    {
        poolMenu._SetScore(false, -1);
        poolMenu._SetScore(true, -1);
    }

    // ================================================================== carom (VRCBCE PoolStateManager.Carom.cs)

    private void HandleJapanese4BallScoring(int otherBallID)
    {
        if (firstHitBallThisTurn == 0) firstHitBallThisTurn = otherBallID;
        else if (secondBallHitThisTurn == 0)
        {
            if (otherBallID == firstHitBallThisTurn) return;
            secondBallHitThisTurn = otherBallID;
            OnLocalCaromPoint(ballTransforms[otherBallID]);
        }
        else if (thirdBallHitThisTurn == 0)
        {
            if (otherBallID == firstHitBallThisTurn || otherBallID == secondBallHitThisTurn) return;
            thirdBallHitThisTurn = otherBallID;
            OnLocalCaromPoint(ballTransforms[otherBallID]);
        }
    }

    private void HandleKorean4BallScoring(int otherBallID)
    {
        int team = isTeam2Turn ? 1 : 0;
        if (otherBallID == 9)
        {
            if (isMadeFoul) return;
            isMadeFoul = true;
            scores[team]--;
            if (scores[team] < 0) scores[team] = 0;
            SpawnParticle(minusOneParticleSystem, ballTransforms[otherBallID]);
        }
        else if (firstHitBallThisTurn == 0) firstHitBallThisTurn = otherBallID;
        else if (otherBallID != firstHitBallThisTurn)
        {
            if (secondBallHitThisTurn != 0) return;
            secondBallHitThisTurn = otherBallID;
            OnLocalCaromPoint(ballTransforms[otherBallID]);
        }
    }

    private void ReportFourBallScore()
    {
        poolMenu._SetScore(false, scores[0]);
        poolMenu._SetScore(true, scores[1]);
    }

    private void OnLocalCaromPoint(Transform ball)
    {
        int team = isTeam2Turn ? 1 : 0;
        isMadePoint = true;
        mainSrc.PlayOneShot(pointMadeSfx, 1.0f);
        scores[team]++;
        if (scores[team] > 10) scores[team] = 10;
        SpawnParticle(plusOneParticleSystem, ball);
    }

    /// <summary>VRCBCE emits one particle at the ball (EmitParams.position), with the system's start values.</summary>
    private void SpawnParticle(ParticleSystem system, Transform ball)
    {
        if (system == null) return;
        // Unity gives an EmitParams particle without a velocity its shape velocity: start speed 0.1 m/s along the cone,
        // which points along the system's forward (up the table). Size 1, lifetime 5 s, white: the systems' start values.
        STParticles.Emit(system, ball.position, system.transform.forward * 0.1f, 1f, 5f, Color.white, 1);
    }

    private void Initialize4Ball()
    {
        bool[] state = { false, true, false, false, true, true, true, true, true, false, true, true, true, true, true, true };
        for (int i = 0; i < NUMBER_OF_SIMULATED_BALLS; i++) ballsArePocketed[i] = state[i];

        currentBallPositions[0] = new Vector3(-SPOT_CAROM_X, 0.0f, 0.0f);
        currentBallPositions[9] = new Vector3(SPOT_CAROM_X, 0.0f, 0.0f);
        currentBallPositions[2] = new Vector3(SPOT_POSITION_X, 0.0f, 0.0f);
        currentBallPositions[3] = new Vector3(-SPOT_POSITION_X, 0.0f, 0.0f);

        currentBallVelocities[0] = Vector3.zero;
        currentBallVelocities[9] = Vector3.zero;
        currentBallVelocities[2] = Vector3.zero;
        currentBallVelocities[3] = Vector3.zero;
        currentAngularVelocities[0] = Vector3.zero;
        currentAngularVelocities[9] = Vector3.zero;
        currentAngularVelocities[2] = Vector3.zero;
        currentAngularVelocities[3] = Vector3.zero;

        SetFourBallColours();
    }

    private void InitializePocketedStateKoreanJapaneseCarom()
    {
        for (int i = 0; i < NUMBER_OF_SIMULATED_BALLS; i++) ballsArePocketed[i] = !(i == 0 || i == 2 || i == 3 || i == 9);
    }

    private Vector3 GetFourBallCueStartingPosition(bool team) =>
        team ? new Vector3(SPOT_CAROM_X, 0.0f, 0.0f) : new Vector3(-SPOT_CAROM_X, 0.0f, 0.0f);

    private void CalculateCaromBallPhysics(int id)
    {
        Vector3 a = currentBallPositions[id];
        float zx = Mathf.Sign(a.x);
        float zz = Mathf.Sign(a.z);

        if (a.x * zx > pR.x)
        {
            Vector3 p = currentBallPositions[id];
            p.x = pR.x * zx;
            currentBallPositions[id] = p;
            ApplyCushionBounce(id, Vector3.left * zx);
        }

        if (a.z * zz > pO.z)
        {
            Vector3 p = currentBallPositions[id];
            p.z = pO.z * zz;
            currentBallPositions[id] = p;
            ApplyCushionBounce(id, Vector3.back * zz);
        }
    }

    private void HandleCaromEndOfTurn()
    {
        if (!fourBallCueLeftTable) return;

        currentBallPositions[0] = GetFourBallCueStartingPosition(isTeam2Turn);
        currentBallVelocities[0] = Vector3.zero;
        currentAngularVelocities[0] = Vector3.zero;

        // Best effort attempt to place the ball somewhere
        if (IsCueContacting())
        {
            currentBallPositions[0] = GetFourBallCueStartingPosition(!isTeam2Turn);
            if (IsCueContacting())
            {
                currentBallPositions[0] = Vector3.zero;
                isFoul = true; // let the player fix it
            }
        }

        fourBallCueLeftTable = false;
    }

    private void ApplyCaromTableColour()
    {
        if (!isTeam2Turn)
        {
            tableSrcColour = pointerColour0;
            cueMaterials[0].SetColor(uniformCueColour, pointerColour0);
            cueMaterials[1].SetColor(uniformCueColour, pointerColour1 * 0.5f);
        }
        else
        {
            tableSrcColour = pointerColour1;
            cueMaterials[0].SetColor(uniformCueColour, pointerColour0 * 0.5f);
            cueMaterials[1].SetColor(uniformCueColour, pointerColour1);
        }
    }

    private void InitializeCaromVisuals()
    {
        pointerColour0 = tableWhite;
        pointerColour1 = tableYellow;
        pointerColour2 = tableRed; // should not be used
        pointerColourErr = tableRed;

        SetBallTexture(sets[2]);
        pointerClothColour = fabricGreen;

        if (pocketBlockers != null) pocketBlockers.SetActive(true);

        if (!isCatchingUp)
        {
            scores[0] = 0;
            scores[1] = 0;
        }

        SetCueBallMeshes(0, 1);
        for (int i = 1; i < NUMBER_OF_SIMULATED_BALLS; i++)
        {
            bool active = i == 2 || i == 3 || i == 9;
            SetBallsActive(i, i, active);
        }
    }

    // ================================================================== three-cushion carom (VRCBCE ThreeCushionCarom.cs)

    private void InitializeThreeCushionCarom()
    {
        InitializePocketedStateThreeCushionCarom();

        // White at an offset to the head, red at the tail, yellow at the head (VRCBCE: "for some reason yellow and
        // red are swapped").
        currentBallPositions[0] = new Vector3(SPOT_POSITION_X, 0.0f, 0.1825f);
        currentBallPositions[9] = new Vector3(-SPOT_POSITION_X, 0f, 0f);
        currentBallPositions[2] = new Vector3(SPOT_POSITION_X, 0.0f, 0.0f);

        currentBallVelocities[0] = Vector3.zero;
        currentBallVelocities[9] = Vector3.zero;
        currentBallVelocities[2] = Vector3.zero;
        currentAngularVelocities[0] = Vector3.zero;
        currentAngularVelocities[9] = Vector3.zero;
        currentAngularVelocities[2] = Vector3.zero;

        SetFourBallColours();
    }

    private void HandleThreeCushionCaromScoring(int otherBallID)
    {
        if (secondBallHitThisTurn != 0) return; // one point a turn

        if (firstHitBallThisTurn == 0)
        {
            firstHitBallThisTurn = otherBallID;
            return;
        }

        if (otherBallID == firstHitBallThisTurn) return;

        secondBallHitThisTurn = otherBallID;

        if (cushionsHitThisTurn < 3) return;            // three cushions before the second object ball
        if (_isGameBreak && firstHitBallThisTurn != 2) return; // on the break, the object ball first

        OnLocalCaromPoint(ballTransforms[otherBallID]);
    }

    private void InitializePocketedStateThreeCushionCarom()
    {
        for (int i = 0; i < NUMBER_OF_SIMULATED_BALLS; i++) ballsArePocketed[i] = !(i == 0 || i == 2 || i == 9);
    }

    private void InitializeThreeCushionCaromVisuals()
    {
        pointerColour0 = tableWhite;
        pointerColour1 = tableYellow;
        pointerColour2 = tableRed;
        pointerColourErr = tableRed;

        SetBallTexture(sets[2]);
        pointerClothColour = fabricGreen;

        if (pocketBlockers != null) pocketBlockers.SetActive(true);

        if (!isCatchingUp)
        {
            scores[0] = 0;
            scores[1] = 0;
        }

        SetCueBallMeshes(0, 1);
        for (int i = 1; i < NUMBER_OF_SIMULATED_BALLS; i++)
        {
            bool active = i == 2 || i == 9;
            SetBallsActive(i, i, active);
        }
    }

    private void HandleThreeCushionCaromEndOfTurn()
    {
        if (!fourBallCueLeftTable) return;

        currentBallVelocities[0] = Vector3.zero;
        currentAngularVelocities[0] = Vector3.zero;

        // The head spot first; if blocked, the blocking ball's spot.
        currentBallPositions[0] = new Vector3(-SPOT_POSITION_X, 0.0f, 0.0f);

        if (IsThreeCushionCueBlockedByOtherCueBall())
        {
            currentBallPositions[0] = Vector3.zero;
            if (IsThreeCushionCueBlockedByObjectBall()) currentBallPositions[0] = new Vector3(SPOT_POSITION_X, 0.0f, 0.0f);
        }
        else if (IsThreeCushionCueBlockedByObjectBall())
        {
            currentBallPositions[0] = new Vector3(SPOT_POSITION_X, 0.0f, 0.0f);
            if (IsThreeCushionCueBlockedByOtherCueBall()) currentBallPositions[0] = Vector3.zero;
        }

        fourBallCueLeftTable = false;
    }

    private bool IsThreeCushionCueBlockedByObjectBall() =>
        (currentBallPositions[0] - currentBallPositions[2]).sqrMagnitude < BALL_DIAMETER_SQUARED;

    private bool IsThreeCushionCueBlockedByOtherCueBall() =>
        (currentBallPositions[0] - currentBallPositions[9]).sqrMagnitude < BALL_DIAMETER_SQUARED;

    // ================================================================== commands (VRCBCE PoolStateManager.Commands.cs)

    private void HandleCueBallHit()
    {
        Log("HandleCueBallHit");
        isRepositioningCueBall = false;
        if (marker != null) marker.SetActive(false);
        if (devhit != null) devhit.SetActive(false);
        if (guideline != null) guideline.SetActive(false);

        _EndHit();
        isPlayerAllowedToPlay = false;
        isFoul = false; // in case the foul marker was not dropped

        cueTipSrc.transform.SetPositionAndRotation(cueTip.transform.position, Quaternion.identity);
        float strength = Mathf.Clamp(currentBallVelocities[0].magnitude * 0.1f, 0f, 1f);
        cueTipSrc.PlayOneShot(hitBallSfx, strength);

        // Not in VRCBCE: a pulse on the strike, on the hand holding the turn's main grip (the cue that struck).
        if (isPlayerInVR && hitHapticAmplitude > 0f)
        {
            STPickupHand hand = cuePickups[TurnCueIndex].currentHand;
            if (hand != STPickupHand.None)
            {
                float amplitude = hitHapticAmplitude * Mathf.Max(0.3f, strength);
                StageTimeInput.PlayHaptics(hand == STPickupHand.Left ? STInputHand.Left : STInputHand.Right, amplitude, 0.08f);
            }
        }

        turnIsRunning = true;
        TakeOwnership();
        RefreshNetworkData(isTeam2Turn);
        // The shot snapshot goes out now, at strike time: later this frame the physics moves the object balls, and the
        // snapshot carries only the cue ball's motion.
        Serialize();
        isSimulatedByUs = true;
    }

    /// <summary>The cue arms a hit (VRCBCE; called by the cue in M5).</summary>
    public void _StartHit()
    {
        if (IsLocalTurn()) isArmed = true;
    }

    public void _EndHit()
    {
        isArmed = false;
    }

    /// <summary>
    /// Ball in hand: places the cue ball where it is (VRCBCE PlaceBall; the marker sends it when dropped). Only for the
    /// local player's own ball in hand: a drop the table forced (hiding the marker, or the ball in hand passing to the
    /// other player) must neither take the table nor end someone else's ball in hand.
    /// </summary>
    public void _PlaceBall()
    {
        Log("PlaceBall");
        if (!isRepositioningCueBall || isGameInMenus || turnIsRunning || !isPlayerAllowedToPlay || !IsLocalTurn()) return;
        if (markerPickup != null && !markerPickup.pickupable) return; // not the local player's marker (any more)
        if (IsCueContacting()) return;

        isRepositioningCueBall = false;
        if (marker != null) marker.SetActive(false);

        isPlayerAllowedToPlay = true;
        isFoul = false;

        TakeOwnership();
        RefreshNetworkData(isTeam2Turn);
    }

    public void _ForceReset()
    {
        StageTimePlayer local = Networking.LocalPlayer;
        if (local != null && local.isInstanceOwner)
        {
            TakeOwnership();
            _Reset(ResetInstanceOwner);
        }
        else if (networkingLocalPlayerID == player1ID || networkingLocalPlayerID == player2ID ||
                 networkingLocalPlayerID == player3ID || networkingLocalPlayerID == player4ID)
        {
            TakeOwnership();
            _Reset(ResetPlayer);
        }
        else if (IsMissingPlayer(player1ID) || IsMissingPlayer(player2ID) || IsMissingPlayer(player3ID) || IsMissingPlayer(player4ID))
        {
            TakeOwnership();
            _Reset(ResetInvalidState);
        }
        else Log("Cannot reset table: you do not have permission");
    }

    private static bool IsMissingPlayer(int id)
    {
        if (id <= 0) return false;
        StageTimePlayer player = StageTimePlayer.GetPlayerById(id);
        return player == null || !player.IsValid();
    }

    public void _UnlockTable()
    {
        TakeOwnership();
        isTableLocked = false;
        RefreshNetworkData(false);
    }

    public void _LockTable()
    {
        TakeOwnership();
        isTableLocked = true;
        RefreshNetworkData(false);
    }

    public void _JoinGame(int playerNumber)
    {
        TakeOwnership();
        switch (playerNumber)
        {
            case 0: player1ID = networkingLocalPlayerID; break;
            case 1: player2ID = networkingLocalPlayerID; break;
            case 2: player3ID = networkingLocalPlayerID; break;
            case 3: player4ID = networkingLocalPlayerID; break;
            default: return;
        }
        RefreshNetworkData(false);
    }

    public void _LeaveGame()
    {
        TakeOwnership();
        switch (localPlayerID)
        {
            case 0: player1ID = 0; break;
            case 1: player2ID = 0; break;
            case 2: player3ID = 0; break;
            case 3: player4ID = 0; break;
            default: return;
        }
        RefreshNetworkData(false); // ReadNetworkData derives localPlayerID from the player ids
    }

    public void _IncreaseTimer()
    {
        TakeOwnership();
        timerSecondsPerShot += 5;
        RefreshNetworkData(false);
        if (timerSecondsPerShot >= 60) timerSecondsPerShot = 60; // VRCBCE clamps after the request, before Udon serializes
    }

    public void _DecreaseTimer()
    {
        TakeOwnership();
        timerSecondsPerShot -= 5;
        if (timerSecondsPerShot <= 0) timerSecondsPerShot = 0;
        RefreshNetworkData(false);
    }

    public void _SelectTeams()
    {
        TakeOwnership();
        isTeams = true;
        RefreshNetworkData(false);
    }

    public void _DeselectTeams()
    {
        TakeOwnership();
        isTeams = false;
        RefreshNetworkData(false);
    }

    public void _EnableGuideline()
    {
        TakeOwnership();
        guideLineEnabled = true;
        RefreshNetworkData(false);
    }

    public void _DisableGuideline()
    {
        TakeOwnership();
        guideLineEnabled = false;
        RefreshNetworkData(false);
    }

    /// <summary>Starts a new match as the host (VRCBCE _StartNewGame).</summary>
    public void _StartNewGame()
    {
        Log("StartNewGame");
        mainSrc.enabled = true;
        if (!isGameInMenus) return;

        gameWasReset = false;
        gameID++;
        turnID = 0;
        _isGameBreak = true;
        isPlayerAllowedToPlay = true;
        isTeam2Turn = false;
        oldIsTeam2Turn = false;
        turnIsRunning = false;
        isOpen = true;
        isGameInMenus = false;
        isTeam2Blue = false;
        isTeam2Winner = false;
        isFoul = false;
        isGameOver = false;

        ApplyTableColour(false);
        TakeOwnership();
        RefreshNetworkData(false);
    }

    public void _Select8Ball() => SelectMode(ModeEightBall);
    public void _Select9Ball() => SelectMode(ModeNineBall);
    public void _Select4BallJapanese() => SelectMode(ModeJapaneseCarom);
    public void _Select4BallKorean() => SelectMode(ModeKoreanCarom);
    public void _SelectThreeCushionCarom() => SelectMode(ModeThreeCushionCarom);

    private void SelectMode(int mode)
    {
        TakeOwnership();
        gameMode = mode;
        RefreshNetworkData(false);
    }

    // ------------------------------------------------------------------ UI events (VRCBCE PoolMenu / UIAnimationManager)

    public void _SignUpAsPlayer1() { if (!poolMenu.isSignedUpToPlay) _JoinGame(0); }
    public void _SignUpAsPlayer2() { if (!poolMenu.isSignedUpToPlay) _JoinGame(1); }
    public void _SignUpAsPlayer3() { if (!poolMenu.isSignedUpToPlay) _JoinGame(2); }
    public void _SignUpAsPlayer4() { if (!poolMenu.isSignedUpToPlay) _JoinGame(3); }

    public void _StartGame()
    {
        if (poolMenu.canStartGame) _StartNewGame();
    }

    /// <summary>The Reset Table button (VRCBCE PoolMenu._EndGame).</summary>
    public void _EndGame()
    {
        StageTimePlayer local = Networking.LocalPlayer;
        if (poolMenu.isSignedUpToPlay || Networking.IsMaster || (local != null && local.isInstanceOwner)) _ForceReset();
    }

    /// <summary>
    /// The guideline toggle (VRCBCE UIAnimationManager._SwitchGuideMode kept its own synced copy of the setting; the
    /// table's synced setting drives the toggle's Animator instead, so the two can't disagree).
    /// </summary>
    public void _SwitchGuideMode()
    {
        if (guideLineEnabled) _DisableGuideline();
        else _EnableGuideline();
    }

    /// <summary>The teams toggle (VRCBCE UIAnimationManager._SwitchTeams).</summary>
    public void _SwitchTeams()
    {
        if (isTeams) _DeselectTeams();
        else _SelectTeams();
    }

    /// <summary>The UI Toggle button: shows or hides the whole menu (VRCBCE InteractToggle).</summary>
    public void _ToggleMenu()
    {
        GameObject menu = poolMenu.gameObject;
        menu.SetActive(!menu.activeSelf);
    }

    // ------------------------------------------------------------------ desktop / cue hooks (M5)

    public void _LocalPlayerEnteredAreaNearTable()
    {
        // VRCBCE ignored VR players here; CanEnterDesktopView checks VR instead, which can change while the world runs.
        isNearTable = true;
        CheckIfCanEnterDesktopTopDownView();
    }

    public void _LocalPlayerLeftAreaNearTable()
    {
        isNearTable = false;
        canEnterDesktopTopDownView = false; // the cue's use prompt and the desktop view read CanEnterDesktopView
    }

    public void _LocalPlayerPickedUpCue()
    {
        numberOfCuesHeldByLocalPlayer++;
        CheckIfCanEnterDesktopTopDownView();
    }

    public void _LocalPlayerDroppedCue()
    {
        if (numberOfCuesHeldByLocalPlayer > 0) numberOfCuesHeldByLocalPlayer--;
        if (numberOfCuesHeldByLocalPlayer == 0) canEnterDesktopTopDownView = false;
    }

    private void CheckIfCanEnterDesktopTopDownView()
    {
        if (!isNearTable || numberOfCuesHeldByLocalPlayer <= 0) return;
        canEnterDesktopTopDownView = true;
    }

    /// <summary>The desktop view opened or closed (VRCBCE OnDesktopTopDownViewStart / Exit).</summary>
    public void _SetDesktopView(bool inView)
    {
        IsInDesktopView = inView;
        if (!inView) isArmed = false;
    }

    /// <summary>
    /// The desktop shot (VRCBCE HandleUpdatingDesktopViewUI on release): cue speed Mathf.Pow(force * 2, 1.4) * 7 m/s
    /// along the turn cue's tip, which the view aims at the cue ball (the strike point is the guideline ray's hit, so
    /// the view's spin offset makes spin). <paramref name="force"/> is VRCBCE's desktopShootForce, 0 to 0.5.
    /// </summary>
    public void _DesktopShoot(float force)
    {
        if (isGameInMenus || !isPlayerAllowedToPlay || turnIsRunning || !IsLocalTurn()) return;
        isDesktopLocalTurn = false;
        HitBallWithCue(cueTip.transform.forward, Mathf.Pow(Mathf.Clamp(force, 0f, 0.5f) * 2.0f, 1.4f) * 7.0f);
    }

    /// <summary>Ball in hand in the desktop view: moves the cue ball by <paramref name="delta"/> (table space), clamped as the marker is.</summary>
    public void _DesktopMoveCueBall(Vector3 delta)
    {
        if (!IsLocalBallInHand) return;
        TakeMarker(); // the marker follows the ball for everyone
        currentBallPositions[0] = ClampToBallInHandArea(currentBallPositions[0] + delta);
        HandleRepositioningCueBall();
        markerMaterial.SetColor(uniformMarkerColour, IsCueContacting() ? markerNotOK : markerOK);
    }

    /// <summary>Ball in hand in the desktop view: places the cue ball (VRCBCE PlaceBall). False while it touches another ball.</summary>
    public bool _DesktopPlaceCueBall()
    {
        if (!IsLocalBallInHand || IsCueContacting()) return false;
        _PlaceBall();
        return true;
    }

    // ------------------------------------------------------------------ debug (local testing until the cues arrive)

    /// <summary>
    /// Strikes the cue ball as if the local player's cue hit it: direction <see cref="debugShotAngle"/> /
    /// <see cref="debugShotElevation"/>, speed <see cref="debugShotSpeed"/>, strike offset <see cref="debugShotSpin"/>.
    /// Goes through VRCBCE's HitBallWithCue, so spin, squirt and jump gating apply.
    /// </summary>
    [ContextMenu("Debug Shoot")]
    public void _DebugShoot()
    {
        if (isGameInMenus || !isPlayerAllowedToPlay || turnIsRunning || !IsLocalTurn()) return;

        float yaw = debugShotAngle * Mathf.Deg2Rad;
        float pitch = debugShotElevation * Mathf.Deg2Rad;
        Vector3 dir = new Vector3(Mathf.Cos(yaw) * Mathf.Cos(pitch), -Mathf.Sin(pitch), Mathf.Sin(yaw) * Mathf.Cos(pitch));
        Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
        Vector3 up = Vector3.Cross(dir, right);
        Vector3 ball = currentBallPositions[0];
        Vector3 start = ball - dir * 0.5f + (right * debugShotSpin.x + up * debugShotSpin.y) * ballRadius;
        if (!IsIntersectingWithSphere(start, dir, ball)) return;

        HitBallWithCue(tableSurface.TransformDirection(dir), Mathf.Min(debugShotSpeed, 999.0f));
    }

    /// <summary>Ball in hand without the marker pickup: moves the marker to <see cref="debugCuePlacement"/> and drops it.</summary>
    [ContextMenu("Debug Place Cue Ball")]
    public void _DebugPlaceCueBall()
    {
        if (!isRepositioningCueBall) return;
        currentBallPositions[0] = debugCuePlacement;
        HandleRepositioningCueBall();
        _PlaceBall();
    }

    private void Log(string message)
    {
        if (enableLogging) Debug.Log($"[Billiards] {name}: {message}");
    }
}
