using StageTime.SDK;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The table menu's display: game mode, timer, teams, guideline, player slots, scores and winner text. A port of
/// VRCBilliards Community Edition's PoolMenu (MIT) for the M.O.O.N skin, with its UIAnimationManager toggles and the
/// LookAtHead in-game panel folded in.
/// The menu's buttons call <see cref="BilliardsTable"/> directly; the table calls this script to update the view.
/// (In VRCBCE the buttons call PoolMenu, which calls the manager, which calls PoolMenu back. StageTime stops scripts
/// that call back into a script that is still running, so the calls only go table → menu here.)
/// </summary>
public class BilliardsMenu : StageTimeBehaviour
{
    // Game modes, as BilliardsTable numbers them.
    private const int ModeEightBall = 0;
    private const int ModeNineBall = 1;
    private const int ModeKoreanCarom = 2;
    private const int ModeJapaneseCarom = 3;
    private const int ModeThreeCushionCarom = 4;

    [Header("Style")]
    public Color selectedColor = Color.white;
    public Color unselectedColor = Color.gray;

    [Header("Menu / Buttons")]
    public bool useUnityUI = true;
    public Button player1UIButton;
    public Button player2UIButton;
    public Button player3UIButton;
    public Button player4UIButton;
    public GameObject resetGameButton;
    public GameObject lockMenu;
    public GameObject mainMenu;
    public GameObject startGameButton;

    [Header("Game Mode")]
    public TMP_Text gameModeTxt;
    public Image[] gameModeButtons = { };
    public string uSA8BallString = "American 8-Ball";
    public string uSA9BallString = "American 9-Ball";
    public string jP4BallString = "Japanese 4-Ball";
    public string kN4BallString = "Korean 4-Ball";
    public string threeCushionCaromString = "Three Cushion Carom";

    [Header("Guide Line")]
    public bool toggleGuideLineButtonsActive = true;
    public GameObject guideLineEnableButton;
    public GameObject guideLineDisableButton;
    public TMP_Text guidelineStatus;
    public Image[] guideLineButtons = { };
    public string guidelineEnabledString = "Guideline On";
    public string guidelineDisabledString = "Guideline Off";
    [Tooltip("The guideline switch (VRCBCE UIAnimationManager uiGuideToggle): bool Toggle = guideline on.")]
    public Animator uiGuideToggle;

    [Header("Timer")]
    public TMP_Text timer;
    public string noTimerText = "No Limit";
    public string timerValueText = "{}s";
    public Image timerButton;
    public Image noTimerButton;
    public TMP_Text visibleTimerDuringGame;
    public Image timerCountdown;
    public string timerOutputFormat = "{}";

    [Header("Teams")]
    public TMP_Text teamsTxt;
    public Image[] teamsButtons = { };
    public string oneVOneString = "Teams: NO";
    public string twoVTwoString = "Teams: YES";
    [Tooltip("The teams switch (VRCBCE UIAnimationManager uiTeamToggle): bool Toggle = teams off, as VRCBCE wires it.")]
    public Animator uiTeamToggle;

    [Header("Players")]
    public GameObject player1Button;
    public GameObject player2Button;
    public GameObject player3Button;
    public GameObject player4Button;
    public GameObject leaveButton;
    public string defaultEmptyPlayerSlotText = "Open Slot";
    public TMP_Text player1MenuText;
    public TMP_Text player2MenuText;
    public TMP_Text player3MenuText;
    public TMP_Text player4MenuText;

    [Header("Score")]
    [Tooltip("Shown only during games; the table info screen is hidden while it shows.")]
    public GameObject inGameScoreDisplay;
    public GameObject tableInfoScreen;
    [Tooltip("Player 1 name on each score display (VRCBCE found these under each of its scores objects by name).")]
    public TMP_Text[] player1Scores = { };
    public TMP_Text[] player2Scores = { };
    public TMP_Text[] player3Scores = { };
    public TMP_Text[] player4Scores = { };
    public TMP_Text[] teamAScores = { };
    public TMP_Text[] teamBScores = { };
    public TMP_Text winnerText;
    public string gameResetText = "The game was ended!";

    [Header("In-game panel (VRCBCE LookAtHead)")]
    public Transform tableUI;
    [Range(0f, 1f)] public float lookAtHeadLerp = 0.5f;

    /// <summary>The local player has a seat in the next game (read by the table's sign-up and reset buttons).</summary>
    [HideInInspector] public bool isSignedUpToPlay;

    /// <summary>The local player is player 1 and may start the game.</summary>
    [HideInInspector] public bool canStartGame;

    private bool isTeams;
    private Transform flatscreenCamera;

    private void Update()
    {
        // VRCBCE LookAtHead: the in-game panel turns to the local player's head, or faces the desktop view's camera
        // while it is open (_StopLookingAtHead).
        if (tableUI == null || !tableUI.gameObject.activeInHierarchy) return;
        if (flatscreenCamera != null)
        {
            tableUI.LookAt(flatscreenCamera);
            return;
        }
        StageTimePlayer local = Networking.LocalPlayer;
        if (local == null) return;
        Vector3 relativePos = local.GetHeadPosition() - tableUI.position;
        if (relativePos == Vector3.zero) return;
        tableUI.rotation = Quaternion.Lerp(tableUI.rotation, Quaternion.LookRotation(relativePos), lookAtHeadLerp);
    }

    /// <summary>The desktop view opened: the in-game panel faces its camera (VRCBCE).</summary>
    public void _EnteredFlatscreenPlayerCamera(Transform cameraTransform)
    {
        if (cameraTransform != null) flatscreenCamera = cameraTransform;
    }

    /// <summary>The desktop view closed: the in-game panel faces the player's head again.</summary>
    public void _LeftFlatscreenPlayerCamera()
    {
        flatscreenCamera = null;
    }

    public void _EnableResetButton()
    {
        resetGameButton.SetActive(true);
        lockMenu.SetActive(false);
        mainMenu.SetActive(false);

        winnerText.text = "";

        if (inGameScoreDisplay != null)
        {
            inGameScoreDisplay.SetActive(true);
            if (tableInfoScreen != null) tableInfoScreen.SetActive(false);
        }
    }

    public void _EnableUnlockTableButton()
    {
        resetGameButton.SetActive(false);
        lockMenu.SetActive(true);
        mainMenu.SetActive(false);

        ResetScoreScreen();
    }

    public void _EnableMainMenu()
    {
        resetGameButton.SetActive(false);
        lockMenu.SetActive(false);
        mainMenu.SetActive(true);
        visibleTimerDuringGame.text = "";

        if (inGameScoreDisplay != null) inGameScoreDisplay.SetActive(false);
        if (tableInfoScreen != null) tableInfoScreen.SetActive(true);
    }

    private void UpdateButtonColors(Image[] buttons, int selectedIndex)
    {
        if (buttons == null) return;
        for (int i = 0; i < buttons.Length; i++)
        {
            Image button = buttons[i];
            if (button == null) continue;
            button.color = i == selectedIndex ? selectedColor : unselectedColor;
        }
    }

    /// <summary>New table state to show (VRCBCE PoolMenu._UpdateMainMenuView; gameMode as BilliardsTable numbers it).</summary>
    public void _UpdateMainMenuView(bool newIsTeams, bool isTeam2Playing, int gameMode, int timeSeconds,
        int player1ID, int player2ID, int player3ID, int player4ID, bool guideline)
    {
        isTeams = newIsTeams;
        if (teamsTxt != null) teamsTxt.text = newIsTeams ? twoVTwoString : oneVOneString;
        UpdateButtonColors(teamsButtons, newIsTeams ? 0 : 1);
        if (uiTeamToggle != null) uiTeamToggle.SetBool("Toggle", !newIsTeams);

        switch (gameMode)
        {
            case ModeEightBall:
                if (gameModeTxt != null) gameModeTxt.text = uSA8BallString;
                UpdateButtonColors(gameModeButtons, 0);
                break;
            case ModeNineBall:
                if (gameModeTxt != null) gameModeTxt.text = uSA9BallString;
                UpdateButtonColors(gameModeButtons, 1);
                break;
            case ModeKoreanCarom:
                if (gameModeTxt != null) gameModeTxt.text = kN4BallString;
                UpdateButtonColors(gameModeButtons, 3);
                break;
            case ModeJapaneseCarom:
                if (gameModeTxt != null) gameModeTxt.text = jP4BallString;
                UpdateButtonColors(gameModeButtons, 2);
                break;
            case ModeThreeCushionCarom:
                if (gameModeTxt != null) gameModeTxt.text = threeCushionCaromString;
                UpdateButtonColors(gameModeButtons, 2);
                break;
        }

        if (timer != null) timer.text = timeSeconds == 0 ? noTimerText : timerValueText.Replace("{}", timeSeconds.ToString());
        if (timerButton != null) timerButton.color = timeSeconds > 0 ? selectedColor : unselectedColor;
        if (noTimerButton != null) noTimerButton.color = timeSeconds <= 0 ? selectedColor : unselectedColor;

        if (leaveButton != null) leaveButton.SetActive(false);
        SetPlayerButtons(false, false);

        bool found = false;
        string defaultText = defaultEmptyPlayerSlotText;

        if (player1ID > 0) found = HandlePlayerState(player1MenuText, player1Scores, player1ID);
        else
        {
            player1MenuText.text = defaultText.Replace("{}", "1");
            SetTexts(player1Scores, "");
        }

        if (player2ID > 0) found = HandlePlayerState(player2MenuText, player2Scores, player2ID);
        else
        {
            player2MenuText.text = defaultText.Replace("{}", "2");
            SetTexts(player2Scores, "");
        }

        if (player3ID > 0) found = HandlePlayerState(player3MenuText, player3Scores, player3ID);
        else
        {
            player3MenuText.text = newIsTeams ? defaultText.Replace("{}", "3") : "";
            SetTexts(player3Scores, "");
        }

        if (player4ID > 0) found = HandlePlayerState(player4MenuText, player4Scores, player4ID);
        else
        {
            player4MenuText.text = newIsTeams ? defaultText.Replace("{}", "4") : "";
            SetTexts(player4Scores, "");
        }

        StageTimePlayer local = Networking.LocalPlayer;
        int id = local != null ? local.playerId : 0;
        if (id == player1ID || id == player2ID || id == player3ID || id == player4ID)
        {
            isSignedUpToPlay = true;
            canStartGame = id == player1ID;
        }
        else
        {
            isSignedUpToPlay = false;
            canStartGame = false;
        }
        startGameButton.SetActive(canStartGame);

        // VRCBCE: "found" is the last filled slot's answer, so the slots open unless player 4 (or the last filled
        // slot) is the local player.
        if (!found) SetPlayerButtons(true, newIsTeams);

        if (toggleGuideLineButtonsActive && !useUnityUI)
        {
            guideLineDisableButton.SetActive(guideline);
            guideLineEnableButton.SetActive(!guideline);
        }
        UpdateButtonColors(guideLineButtons, guideline ? 0 : 1);
        if (guidelineStatus != null) guidelineStatus.text = guideline ? guidelineEnabledString : guidelineDisabledString;
        if (uiGuideToggle != null) uiGuideToggle.SetBool("Toggle", guideline);
    }

    /// <summary>Enables (or disables) the player 1/2 slot buttons, and 3/4 when <paramref name="teams"/>.</summary>
    private void SetPlayerButtons(bool open, bool teams)
    {
        if (useUnityUI)
        {
            player1UIButton.interactable = open;
            player2UIButton.interactable = open;
            if (!open || teams)
            {
                player3UIButton.interactable = open;
                player4UIButton.interactable = open;
            }
        }
        else
        {
            player1Button.SetActive(open);
            player2Button.SetActive(open);
            if (!open || teams)
            {
                player3Button.SetActive(open);
                player4Button.SetActive(open);
            }
        }
    }

    private bool HandlePlayerState(TMP_Text menuText, TMP_Text[] scoreTexts, int playerID)
    {
        StageTimePlayer player = StageTimePlayer.GetPlayerById(playerID);
        if (player == null || !player.IsValid()) return false;

        string displayName = player.displayName;
        menuText.text = displayName;
        SetTexts(scoreTexts, displayName);

        if (!player.isLocal) return false;

        leaveButton.SetActive(true);
        SetPlayerButtons(false, false);
        return true;
    }

    private static void SetTexts(TMP_Text[] texts, string value)
    {
        for (int i = 0; i < texts.Length; i++) texts[i].text = value;
    }

    public void _SetScore(bool isTeam2, int score)
    {
        if (score < 0)
        {
            SetTexts(teamAScores, "");
            SetTexts(teamBScores, "");
            return;
        }
        SetTexts(isTeam2 ? teamBScores : teamAScores, score.ToString());
    }

    /// <summary>The game was reset (reason as BilliardsTable numbers it).</summary>
    public void _GameWasReset(int reason)
    {
        // VRCBCE PoolStateManager.ToReasonString
        switch (reason)
        {
            case 2: winnerText.text = "The table was in an invalid state and has been reset"; break;
            case 3: winnerText.text = "A player left, so the table was reset."; break;
            case 0: winnerText.text = "The instance owner reset the table."; break;
            case 1: winnerText.text = "A player has reset the table"; break;
            default: winnerText.text = "No reason"; break;
        }
    }

    public void _TeamWins(bool isTeam2)
    {
        string player1 = player1Scores.Length > 0 ? player1Scores[0].text : "";
        string player2 = player2Scores.Length > 0 ? player2Scores[0].text : "";
        string player3 = player3Scores.Length > 0 ? player3Scores[0].text : "";
        string player4 = player4Scores.Length > 0 ? player4Scores[0].text : "";

        if (isTeams)
        {
            if (isTeam2)
                winnerText.text = player2 == "" || player4 == "" ? "Team 2 wins!" : player2 + " and " + player4 + " win!";
            else
                winnerText.text = player1 == "" || player3 == "" ? "Team 1 wins!" : player1 + " and " + player3 + " win!";
            return;
        }

        // VRCBCE says "Player 1 wins!" for an unnamed player 2 as well; kept.
        if (isTeam2) winnerText.text = player2 == "" ? "Player 1 wins!" : player2 + " wins!";
        else winnerText.text = player1 == "" ? "Player 1 wins!" : player1 + " wins!";
    }

    private void ResetScoreScreen()
    {
        SetTexts(player1Scores, "");
        SetTexts(player2Scores, "");
        SetTexts(player3Scores, "");
        SetTexts(player4Scores, "");
        SetTexts(teamAScores, "");
        SetTexts(teamBScores, "");
        winnerText.text = "";
    }
}
