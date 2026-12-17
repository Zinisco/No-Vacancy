using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using static DirectoryUI;

public class MainMenuUI : MonoBehaviour
{
    [Header("Managers")]
    [SerializeField] private SettingsManager settingsManager;

    private LevelProgressManager Progress => LevelProgressManager.Instance;
    private Button resume, directory;
    private RectTransform panel;
    private TMP_Text error;
    private bool launching;
    private CanvasGroup controls;

    private void Start()
    {
        controls = transform.Find("MainMenuUI").gameObject.AddComponent<CanvasGroup>();
        controls.transform.localScale = Vector3.one * 1.35f;
        var title = controls.transform.Find("Text (TMP)").GetComponent<TMP_Text>();
        title.rectTransform.sizeDelta = new Vector2(480, 180);
        title.rectTransform.anchoredPosition = new Vector2(0, 234);
        title.fontSize = 62;
        resume = Position("Continue_Button", 85);
        directory = Action(controls.transform, "Directory_Button", "Hotel Directory", 0, 10, 330, 60, Brass, Ink, OpenDirectory);
        Position("NewGame_Button", -65);
        Position("Options_Button", -140);
        Position("Quit_Button", -215);
        Refresh();
        if (Progress.ConsumeSummary())
            ShowCompletion();
        else if (Progress.DirectoryReturn.HasValue)
            OpenDirectory();
    }

    private Button Position(string name, float y)
    {
        var button = controls.transform.Find(name).GetComponent<Button>();
        var rect = (RectTransform)button.transform;
        rect.localScale = Vector3.one;
        rect.sizeDelta = new Vector2(330, 60);
        rect.anchoredPosition = new Vector2(0, y);
        var label = button.GetComponentInChildren<TMP_Text>();
        label.text = label.text.Trim();
        label.fontSize = 28;
        return button;
    }

    internal void Refresh()
    {
        directory.interactable = Progress.HasCampaign;
        bool ending = Progress.CanResumeEnding;
        resume.GetComponentInChildren<TMP_Text>().text = ending ? "Resume Ending" : "Continue";
        resume.interactable = ending || (Progress.HasCampaign && !Progress.ConfiguredContentCompleted);
    }

    private RectTransform Overlay(string name)
    {
        controls.interactable = controls.blocksRaycasts = false;
        controls.alpha = 0;
        if (error != null)
            error.gameObject.SetActive(false);
        panel = Box(transform, name, 0, 0, 0, 0, Ink, true);
        panel.anchorMin = Vector2.zero;
        panel.anchorMax = Vector2.one;
        return panel;
    }

    private void ShowCompletion()
    {
        var summary = Overlay("Completion Summary");
        Box(summary, "Left rule", -205, 344, 230, 3, Brass);
        Box(summary, "Right rule", 205, 344, 230, 3, Brass);
        Star(summary, 0, 344, 92, Brass);
        Label(summary, "Heading", Progress.SummaryHeading, 0, 206, 1600, 128, 88, Paper, true);
        Label(summary, "Message", Progress.SummaryMessage, 0, 94, 1450, 76, 40, Paper);

        var stats = Box(summary, "Statistics", 0, -88, 960, 214, Paper);
        Box(stats, "Divider", 0, 0, 2, 126, Teal);
        Label(stats, "Level caption", "Levels Completed", -240, 46, 440, 50, 31, Teal, true);
        Label(stats, "Levels", $"{Progress.CompletedLevelCount} / {Progress.ConfiguredLevelCount}",
            -240, -30, 440, 90, 58, Ink, true);
        Label(stats, "Star caption", "Stars Earned", 240, 46, 440, 50, 31, Teal, true);
        Label(stats, "Stars", $"{Progress.CampaignStars} / {Progress.CampaignMaximumStars}",
            240, -30, 440, 90, 58, Ink, true);

        Action(summary, "Directory", "Hotel Directory", -199, -326, 368, 88, Brass, Ink, () =>
        {
            if (panel != summary)
                return;
            ClosePanel();
            OpenDirectory();
        });
        Action(summary, "Menu", "Main Menu", 199, -326, 368, 88, Teal, Paper, ClosePanel);
    }

    public void OpenDirectory()
    {
        if (launching || panel != null || !Progress.HasCampaign)
            return;
        new HotelDirectory(this, Overlay("Hotel Directory"), Progress);
        Progress.ClearDirectoryReturn();
    }

    public void ClosePanel()
    {
        if (launching || panel == null)
            return;
        panel.gameObject.SetActive(false);
        Destroy(panel.gameObject);
        panel = null;
        controls.alpha = 1;
        controls.interactable = controls.blocksRaycasts = true;
        Refresh();
    }

    private void Update()
    {
        if (panel != null && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            ClosePanel();
    }

    public void NewGame()
    {
        if (launching || panel != null)
            return;
        if (!Progress.HasCampaign)
        {
            Launch(Progress.TryStartNewGame);
            return;
        }

        var dialog = Box(Overlay("Confirm New Game"), "Confirmation", 0, 0, 850, 408, Paper);
        Label(dialog, "Heading", "Start a new game?", 0, 120, 800, 80, 48, Ink, true);
        Label(dialog, "Warning", "Your current campaign progress and star ratings\nwill be lost.",
            0, 10, 790, 110, 31, Ink);
        Action(dialog, "Cancel", "Cancel", -190, -112, 320, 74, Slate, Paper, ClosePanel);
        Action(dialog, "Confirm", "Start New Game", 190, -112, 320, 74, Teal, Paper,
            () => Launch(Progress.TryStartNewGame));
    }

    public void ContinueGame()
    {
        if (panel != null || !Progress.HasCampaign)
            return;
        if (Progress.CanResumeEnding)
            Launch(Progress.ResumeEnding);
        else if (Progress.ConfiguredContentCompleted)
            OpenDirectory();
        else
            Launch(Progress.TryContinue);
    }

    internal void Launch(System.Func<bool> start)
    {
        if (launching)
            return;
        launching = true;
        if (start())
            return;
        launching = false;
        if (error != null)
            Destroy(error.gameObject);
        error = Label(panel != null ? panel : controls.transform, "Launch error",
            "Could not load this puzzle. Your progress is unchanged.", 0, panel != null ? -515 : -310,
            1400, 42, 25, Brass, true);
    }

    public void OpenSettings()
    {
        if (settingsManager != null)
            settingsManager.OpenSettings();
    }

    public void QuitGame()
    {
        Debug.Log("Quit Game");
        Application.Quit();
    }
}
