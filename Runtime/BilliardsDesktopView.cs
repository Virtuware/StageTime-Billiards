using StageTime.SDK;
using TMPro;
using UnityEngine;

/// <summary>
/// The table's desktop view (VRCBCE's desktop mode: PoolStateManager's desktop camera and HandleUpdatingDesktopViewUI,
/// the Desktop UI and ScreenspaceUI), on the table's own <see cref="STCamera"/>, for desktop and phone players. A
/// player holding a cue near the table presses Use (or SecondaryUse, VRCBCE's E) to look down the turn's cue; the
/// mouse, the right stick or a swipe turns the aim around the cue ball and tilts the cue, WASD or the move stick sets the
/// spin, holding Use charges the shot and releasing it shoots. While it isn't the player's turn the camera looks down
/// on the table from above. Jump (VRCBCE's Esc) or SecondaryUse leaves; dropping the cue, leaving the table or the
/// game ending closes it too. With ball in hand the same view places the cue ball first (not in VRCBCE, which only had
/// the marker pickup). Every table has its own view, so players at different tables each get their own camera.
/// </summary>
public class BilliardsDesktopView : StageTimeBehaviour
{
    // VRCBCE constants.
    private const float DefaultDesktopCueAngle = 10.0f;
    private const float MaxDesktopCueAngle = 89.0f;
    private const float MinDesktopCueAngle = 0.0f;
    private const float DesktopShotPowerMult = 0.15f;
    private const float MaxDesktopShootForce = 0.5f;
    private const float CueDistanceBehindBall = 0.89f;
    private const float HitPointMaxRadius = 0.9f;
    // VRCBCE turned the aim 0.25 degrees a frame while an arrow key was down (15 degrees a second at 60 fps).
    private const float ArrowAimDegreesPerSecond = 15f;
    // Ball in hand in this view (not in VRCBCE): how fast the move input and the look input move the cue ball.
    private const float PlaceMoveMetresPerSecond = 0.5f;
    private const float PlaceLookMetresPerDegree = 0.005f;
    // A touch on the on-screen use button shorter than this (0.15 s of charge) is a tap, not a shot (not in VRCBCE,
    // whose quick click shoots softly; that stays for the mouse and gamepads).
    private const float TouchMinShootForce = DesktopShotPowerMult * 0.15f;

    public BilliardsTable table;
    public BilliardsMenu poolMenu;
    [Tooltip("This object's ST Camera.")]
    public STCamera cam;
    [Tooltip("The cue parents of team 1 and team 2 (VRCBCE desktopCueParents).")]
    public Transform[] cueParents;

    [Header("HUD (a Screen Space canvas: drawn on desktop and phones, hidden in VR; shown with SetActive)")]
    public GameObject hud;
    [Tooltip("The HUD's content: stretched to the screen's safe area (notches, rounded corners, system bars).")]
    public RectTransform hudSafeArea;
    [Tooltip("Scaled from 0 to 1 on Y with the shot power (VRCBCE's power bar).")]
    public Transform powerFill;
    [Tooltip("Scaled from 0 to 1 on Y with the cue tilt (VRCBCE tiltAmount).")]
    public Transform tiltFill;
    [Tooltip("Moves inside the spin circle (VRCBCE desktop_hit).")]
    public Transform spinDot;
    [Tooltip("The spin circle's radius in canvas units.")]
    public float spinRadius = 80f;
    public TMP_Text statusText;
    public TMP_Text controlsText;

    [Header("Prompts")]
    public string yourShotText = "Your shot";
    public string waitingText = "Waiting for your turn";
    public string ballInHandText = "Ball in hand: move the cue ball, then press Use to place it";
    public string ballBlockedText = "Ball in hand: the cue ball touches another ball";
    [TextArea] public string keyboardControls = "Aim: mouse   Tilt: mouse up/down or Up/Down   Spin: W A S D\nShoot: hold left mouse, release   Leave: Space or F   Drop cue: right mouse";
    [TextArea] public string gamepadControls = "Aim and tilt: right stick   Spin: left stick\nShoot: hold right trigger, release   Leave: Y or left trigger   Drop cue: B";
    [TextArea] public string touchControls = "Aim and tilt: swipe   Spin: move stick\nShoot: hold the use button, release   Leave: jump button   Drop cue: drop button";
    [TextArea] public string keyboardPlaceControls = "Move the cue ball: W A S D or mouse   Place: left mouse   Leave: Space or F";
    [TextArea] public string gamepadPlaceControls = "Move the cue ball: sticks   Place: right trigger   Leave: Y or left trigger";
    [TextArea] public string touchPlaceControls = "Move the cue ball: move stick or swipe   Place: use button   Leave: jump button";

    [Header("Debug (local preview tests)")]
    [Tooltip("Added to StageTimeInput.lookDelta every frame (degrees).")]
    public Vector2 debugLookDelta;
    [Tooltip("Added to StageTimeInput.move every frame.")]
    public Vector2 debugMove;

    private bool isInView;
    private int enteredFrame;
    private bool isEnteringThisFrame;
    private bool canEnterSeen;
    private bool useArmedForEntry;
    private bool useHeld;
    private bool usePressed;
    private bool useBlocked; // the press that placed the cue ball doesn't charge a shot
    private Vector3 initialLocalPosition;
    private Quaternion initialLocalRotation;

    // VRCBCE desktop state (table space).
    private Vector3 desktopAimPoint = new Vector3(0.0f, 2.0f, 0.0f);
    private Vector3 desktopHitPoint;
    private float desktopAngle = DefaultDesktopCueAngle;
    private bool isDesktopShootingIn;
    private bool isDesktopSafeRemove = true;
    private Vector3 desktopShootVector;
    private Vector3 desktopSafeRemovePoint;
    private float desktopShootForce;
    private int turnSerial;
    private bool shownPlacing;
    private bool isInVR; // the table's CanEnterDesktopView is false in VR, so the view has nothing to poll (M7)

    private void Start()
    {
        initialLocalPosition = transform.localPosition;
        initialLocalRotation = transform.localRotation;
        if (hud != null) hud.SetActive(false);
        turnSerial = table.DesktopTurnSerial;
        ReadVR();
    }

    private void ReadVR()
    {
        StageTimePlayer local = Networking.LocalPlayer;
        isInVR = local != null && local.IsUserInVR();
    }

    private void OnDisable()
    {
        if (isInView) Exit();
    }

    // ------------------------------------------------------------------ input events

    public override void OnInputUse(bool value, STInputArgs args)
    {
        if (!isInView)
        {
            // VRCBCE InputUse: Use opens the view. The click that picked the cue up doesn't count.
            if (!value) useArmedForEntry = true;
            else if (useArmedForEntry && table.CanEnterDesktopView) Enter();
            return;
        }

        // The release StageTime sends when its menu or a text field takes the input isn't the player letting go: the
        // charge was cancelled in OnInputBlockedChanged, so it doesn't shoot.
        if (StageTimeInput.isBlocked) return;
        if (value && !useHeld) usePressed = true;
        useHeld = value;
        if (!value) useBlocked = false;
    }

    /// <summary>SecondaryUse (F, the left trigger) opens and closes the view: VRCBCE's E.</summary>
    public override void OnInputSecondaryUse(bool value, STInputArgs args)
    {
        if (value) _ToggleDesktopView();
    }

    /// <summary>Jump (Space, Y, the jump button) leaves the view: VRCBCE's Esc, which opens StageTime's menu.</summary>
    public override void OnInputJump(bool value, STInputArgs args)
    {
        if (value && isInView) Exit();
    }

    /// <summary>StageTime's menu or a text field took the input: cancel a charging shot (no shot on that release).</summary>
    public override void OnInputBlockedChanged(bool blocked)
    {
        if (!blocked || !isInView) return;
        if (isDesktopShootingIn) desktopAimPoint = desktopSafeRemovePoint; // the aim as it was before charging
        isDesktopShootingIn = false;
        desktopShootForce = 0f;
        useHeld = false;
        usePressed = false;
        useBlocked = false;
    }

    /// <summary>The screen was resized or rotated, or its safe area changed.</summary>
    public override void OnScreenChanged()
    {
        if (isInView) LayoutHud();
    }

    public override void OnInputDeviceChanged()
    {
        ReadVR();
        if (isInView) UpdateControlsText();
    }

    public override void OnCameraDeactivated()
    {
        // Another world camera with a higher priority took over, or the player entered VR.
        if (isInView) Exit();
    }

    /// <summary>Opens or closes the view (VRCBCE _ToggleDesktopUITopDownView).</summary>
    public void _ToggleDesktopView()
    {
        if (isInView) Exit();
        else if (table.CanEnterDesktopView) Enter();
    }

    // ------------------------------------------------------------------ view

    private void Update()
    {
        // In VR the view can't open (CanEnterDesktopView is false), so skip the call into the table (M7).
        if (isInVR && !isInView)
        {
            canEnterSeen = false;
            return;
        }

        bool canEnter = table.CanEnterDesktopView;
        // Arm entry by Use only once the button is up after the cue was picked up (Use and Grab share the click).
        if (canEnter && !canEnterSeen) useArmedForEntry = !StageTimeInput.GetButton(STInputButton.Use);
        canEnterSeen = canEnter;

        if (!isInView) return;

        // VRCBCE leaves when the cue is put down (_OnPutDownCueLocally); leaving the table or the game ending (the cue
        // is taken away) closes it as well.
        if (!canEnter || !table.TableIsActive)
        {
            Exit();
            return;
        }

        // The camera was never shown (a higher priority camera won) or was lost without OnCameraDeactivated: leave,
        // before a charging shot is released into a view the player can't see.
        if (Time.frameCount > enteredFrame && !cam.isActive)
        {
            Exit();
            return;
        }

        HandleUpdatingDesktopViewUI();
        usePressed = false;
    }

    private void Enter()
    {
        if (isInView || !STCamera.isSupported || !cam.Activate()) return;
        isInView = true;
        enteredFrame = Time.frameCount;
        isEnteringThisFrame = true;
        useHeld = false;
        usePressed = false;
        useBlocked = false;
        isDesktopShootingIn = false;
        desktopShootForce = 0f;

        // VRCBCE locked the player in place; the camera's Lock Movement and Lock Look do that while it is shown.
        table._SetDesktopView(true);
        if (poolMenu != null) poolMenu._EnteredFlatscreenPlayerCamera(transform);
        LayoutHud();
        if (hud != null) hud.SetActive(true);
        shownPlacing = false;
        UpdateControlsText();
        PlaceCamera();
    }

    private void Exit()
    {
        if (!isInView) return;
        isInView = false;
        isDesktopShootingIn = false;
        desktopShootForce = 0f;
        useHeld = false;

        cam.Deactivate();
        table._SetDesktopView(false);
        if (poolMenu != null) poolMenu._LeftFlatscreenPlayerCamera();
        if (hud != null) hud.SetActive(false);
        transform.SetLocalPositionAndRotation(initialLocalPosition, initialLocalRotation);
    }

    /// <summary>VRCBCE HandleUpdatingDesktopViewUI, plus ball in hand.</summary>
    private void HandleUpdatingDesktopViewUI()
    {
        if (isEnteringThisFrame)
        {
            isEnteringThisFrame = false;
            UpdateHud();
            return;
        }

        float dt = Time.deltaTime;
        Vector2 look = StageTimeInput.lookDelta + debugLookDelta; // mouse, right stick, swipe: degrees
        float lookHorizontal = look.x;
        float lookVertical = look.y;
        if (StageTimeInput.method == STInputMethod.Keyboard)
        {
            // The arrow keys (StageTimeInput.look on a keyboard; on a gamepad it is the right stick, already in lookDelta).
            Vector2 arrows = StageTimeInput.look;
            if (arrows.y != 0f) lookVertical = arrows.y * table.desktopAngleIncrement * dt;
            if (arrows.x != 0f) lookHorizontal = arrows.x * ArrowAimDegreesPerSecond * dt;
        }
        Vector2 move = StageTimeInput.move + debugMove;

        int serial = table.DesktopTurnSerial;
        if (serial != turnSerial)
        {
            turnSerial = serial;
            desktopHitPoint = Vector3.zero; // VRCBCE OnLocalTurnStart: reset the hit point
        }

        Vector3 ball = table.CueBallPosition;

        if (table.IsLocalBallInHand)
        {
            PlaceCueBall(move, look, dt);
            UpdateHud();
            return;
        }

        desktopHitPoint += new Vector3(move.x, 0f, move.y) * dt;
        if (desktopHitPoint.magnitude > HitPointMaxRadius) desktopHitPoint = desktopHitPoint.normalized * HitPointMaxRadius;

        Vector3 dir = desktopAimPoint - ball;
        dir = Quaternion.Euler(0f, lookHorizontal, 0f) * dir;
        desktopAimPoint = dir + ball;

        if (!table.IsDesktopLocalTurn)
        {
            isDesktopShootingIn = false;
            desktopShootForce = 0f;
            transform.SetLocalPositionAndRotation(initialLocalPosition, initialLocalRotation);
            UpdateHud();
            return;
        }

        Vector3 ncursor = desktopAimPoint;
        ncursor.y = 0.0f;
        Vector3 delta = ncursor - ball;
        Transform cue = cueParents[table.TurnCueIndex];

        if (useHeld && !useBlocked)
        {
            if (!isDesktopShootingIn)
            {
                isDesktopShootingIn = true;
                desktopShootVector = delta.normalized;   // the shooting line
                desktopSafeRemovePoint = desktopAimPoint; // the aim, restored after the shot
            }

            desktopShootForce += dt * DesktopShotPowerMult;
            isDesktopSafeRemove = desktopShootForce < 0.0f;
            desktopShootForce = Mathf.Clamp(desktopShootForce, 0.0f, MaxDesktopShootForce);
            delta = desktopShootVector;
        }
        else
        {
            if (isDesktopShootingIn)
            {
                // Released: shoot along the cue as it is now (the table strikes where the cue's tip ray meets the ball).
                // A tap on a touch screen doesn't shoot (a finger brushing the button).
                bool tap = StageTimeInput.method == STInputMethod.Touch && desktopShootForce < TouchMinShootForce;
                if (!isDesktopSafeRemove && !tap) table._DesktopShoot(desktopShootForce);
                desktopAimPoint = desktopSafeRemovePoint;
                delta = desktopShootVector;
            }

            isDesktopShootingIn = false;
            desktopShootForce = 0.0f;
        }

        desktopAngle = Mathf.Clamp(desktopAngle + lookVertical, MinDesktopCueAngle, MaxDesktopCueAngle);

        Quaternion xr = Quaternion.AngleAxis(desktopAngle, Vector3.right);
        Quaternion r = Quaternion.AngleAxis(Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg, Vector3.up);
        float spacing = table.BALL_PL_X;
        Vector3 worldHit = new Vector3(desktopHitPoint.x * spacing, desktopHitPoint.z * spacing, -CueDistanceBehindBall - desktopShootForce);

        Transform surface = table.tableSurface;
        cue.rotation = surface.rotation * (r * xr);
        cue.position = surface.TransformPoint(ball + (r * xr * worldHit));

        // The camera looks down the cue from its butt.
        transform.SetPositionAndRotation(cue.position, cue.rotation);
        UpdateHud();
    }

    /// <summary>Ball in hand: the camera looks down from above; move and look move the cue ball, Use places it.</summary>
    private void PlaceCueBall(Vector2 move, Vector2 look, float dt)
    {
        transform.SetLocalPositionAndRotation(initialLocalPosition, initialLocalRotation);
        isDesktopShootingIn = false;
        desktopShootForce = 0f;

        // From above, the camera's right is the table's +X and its up is the table's +Z.
        Vector3 delta = new Vector3(move.x, 0f, move.y) * (PlaceMoveMetresPerSecond * dt) +
                        new Vector3(look.x, 0f, look.y) * PlaceLookMetresPerDegree;
        if (delta != Vector3.zero) table._DesktopMoveCueBall(delta);
        if (usePressed && table._DesktopPlaceCueBall()) useBlocked = true;
    }

    private void PlaceCamera()
    {
        transform.SetLocalPositionAndRotation(initialLocalPosition, initialLocalRotation);
    }

    // ------------------------------------------------------------------ HUD

    private void LayoutHud()
    {
        if (hudSafeArea == null) return;
        hudSafeArea.anchorMin = StageTimeScreen.safeAreaMin;
        hudSafeArea.anchorMax = StageTimeScreen.safeAreaMax;
    }

    private void UpdateHud()
    {
        if (hud == null) return;
        bool placing = table.IsLocalBallInHand;
        if (placing != shownPlacing)
        {
            shownPlacing = placing;
            UpdateControlsText();
        }

        // VRCBCE: the power bar runs from its start to the top bar as desktopShootForce goes 0 → 0.5.
        if (powerFill != null) powerFill.localScale = new Vector3(1f, desktopShootForce * 2.0f, 1f);
        if (tiltFill != null) tiltFill.localScale = new Vector3(1f, Mathf.InverseLerp(MinDesktopCueAngle, MaxDesktopCueAngle, desktopAngle), 1f);
        if (spinDot != null) spinDot.localPosition = new Vector3(desktopHitPoint.x * spinRadius, desktopHitPoint.z * spinRadius, 0f);

        if (statusText != null)
        {
            string status;
            if (placing) status = table.IsCueBallBlocked ? ballBlockedText : ballInHandText;
            else status = table.IsDesktopLocalTurn ? yourShotText : waitingText;
            if (statusText.text != status) statusText.text = status;
        }
    }

    private void UpdateControlsText()
    {
        if (controlsText == null) return;
        STInputMethod method = StageTimeInput.method;
        bool placing = table.IsLocalBallInHand;
        string text;
        if (method == STInputMethod.Gamepad) text = placing ? gamepadPlaceControls : gamepadControls;
        else if (method == STInputMethod.Touch) text = placing ? touchPlaceControls : touchControls;
        else text = placing ? keyboardPlaceControls : keyboardControls;
        controlsText.text = text;
    }
}
