#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public partial class PuzzleGenerationTests
{
    private static Button MenuButton(string path) => GameObject.Find(path).GetComponent<Button>();
    private static void PressMenu(string path)
    {
        var button = MenuButton(path);
        button.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
    }

    private static void RefreshMenu() =>
        DialogueCall(UnityEngine.Object.FindFirstObjectByType(GameType("MainMenuUI")), "Refresh");

    private static string MenuText(string path)
    {
        var label = GameObject.Find(path).GetComponents<Component>()
            .First(c => c.GetType().GetProperty("text") != null);
        return (string)ReadProperty(label, "text");
    }

    [UnityTest]
    public IEnumerator DirectorySelectionReplayAndBestRefresh() => IsolatedCampaign(DirectoryFlow);

    private static IEnumerator DirectoryFlow(Component p, string prefix)
    {
        yield return null;
        RefreshMenu();
        Assert.That(MenuButton("Continue_Button").interactable, Is.False);
        Assert.That(MenuButton("Directory_Button").interactable, Is.False);
        UnityEngine.Random.InitState(102);
        PressMenu("NewGame_Button");
        string original = PuzzleJson(p);
        yield return WaitFor(() => IsPlaying(ActiveDialogue()), "Title");
        Call(ActiveDialogue(), "Skip");
        yield return WaitFor(() => Get(ActiveDialogue(), "currentSequence") != null, "Intro");
        Call(ActiveDialogue(), "Skip");
        yield return WaitFor(() => TutorialActive(ActiveTutorial()), "Opening");
        yield return null;
        DialogueCall(ActiveTutorial(), "Skip");
        yield return WaitFor(() => BoardIdle(ActiveBoard()), "Opening ready");
        yield return SubmitOpening(false);
        yield return SceneManager.LoadSceneAsync("MainMenu");
        yield return null;
        string saved = PlayerPrefs.GetString(prefix + "CampaignRecords");
        PressMenu("Directory_Button");
        Assert.That(GameObject.Find("Hotel").transform.childCount, Is.EqualTo(4));
        Assert.That(MenuText("Selection"), Is.EqualTo("Coming Home"));
        Assert.That(MenuText("Best"), Does.Contain("Level 2"));
        Assert.That(MenuButton("Room 1-3/Door").interactable, Is.False);
        PressMenu("Room 1-3/Door");
        Assert.That(MenuText("Best"), Does.Contain("Level 2"));
        PressMenu("Room 1-1/Door");
        Assert.That(MenuText("Launch/Caption"), Is.EqualTo("Replay Level"));
        Assert.That(MenuText("Best"), Does.Contain("Best 2"));
        PressMenu("Room 1-2/Door");
        Assert.That(MenuText("Launch/Caption"), Is.EqualTo("Play Level"));
        Assert.That(PlayerPrefs.GetString(prefix + "CampaignRecords"), Is.EqualTo(saved));
        PressMenu("Hotel Directory/Launch");
        yield return ReadyForGuests(null);
        string destination = PuzzleJson(p);
        yield return SceneManager.LoadSceneAsync("MainMenu");
        yield return null;
        PressMenu("Directory_Button");
        foreach (bool perfect in new[] { true, false })
        {
            PressMenu("Room 1-1/Door");
            PressMenu("Hotel Directory/Launch");
            yield return ReadyForGuests(null);
            Assert.That(PuzzleJson(p), Is.EqualTo(original));
            yield return SubmitOpening(perfect);
            PressMenu("ContinueButton");
            yield return WaitFor(() => GameObject.Find("Hotel Directory") != null, "Return to selected room");
            Assert.That(MenuText("Best"), Does.Contain("Level 1"));
            Assert.That(MenuText("Best"), Does.Contain("Best 5"));
            Assert.That(MenuButton("Room 1-1/Door").transform.Cast<Transform>().Count(x => x.name == "Star"), Is.EqualTo(5));
            Assert.That(ReadProperty(p, "CampaignDestination"), Is.EqualTo((0, 2)));
        }
        PressMenu("Hotel Directory/Back");
        PressMenu("Continue_Button");
        yield return ReadyForGuests(null);
        Assert.That(PuzzleJson(p), Is.EqualTo(destination));
    }

    [UnityTest]
    public IEnumerator DirectoryLegacyFailuresAndConfirmation() => IsolatedCampaign(DirectoryLegacy);

    private IEnumerator DirectoryLegacy(Component p, string prefix)
    {
        yield return null;
        var (catalog, chapters) = DialogueCatalog();
        Set(p, "chapterCatalog", catalog);
        PlayerPrefs.SetInt(prefix + "CurrentStoryLevel", 7);
        PlayerPrefs.SetInt(prefix + "CurrentPuzzleSeed", 101);
        PlayerPrefs.SetInt(prefix + "Audio", 42);
        RefreshMenu();
        PressMenu("Directory_Button");
        PressMenu("Room 1-1/Door");
        Assert.That(MenuText("Best"), Does.Contain("Completed"));
        Assert.That(GameObject.Find("Room 1-1/Door/Check"), Is.Not.Null);
        Assert.That(GameObject.Find("Room 1-1/Door/Star"), Is.Null);
        Assert.That(PlayerPrefs.HasKey(prefix + "CampaignRecords"), Is.False);
        var settings = Get(chapters[0], "baseGeneratorSettings");
        Set(chapters[0], "baseGeneratorSettings", null);
        var failure = new System.Text.RegularExpressions.Regex("no base generator settings");
        LogAssert.Expect(LogType.Error, failure);
        PressMenu("Hotel Directory/Launch");
        Assert.That(GameObject.Find("Launch error"), Is.Not.Null);
        Assert.That(PlayerPrefs.HasKey(prefix + "CampaignRecords"), Is.False);
        Set(chapters[0], "baseGeneratorSettings", settings);
        PressMenu("Hotel Directory/Launch");
        yield return ReadyForGuests(null);
        Assert.That(Call(p, "UsesReplacementPuzzle", 0, 1), Is.True);
        yield return SubmitOpening(true);
        PressMenu("ContinueButton");
        yield return WaitFor(() => GameObject.Find("Hotel Directory") != null, "Replay return");
        Assert.That(MenuText("Best"), Does.Contain("Best 5"));
        Assert.That(MenuButton("Room 2-2/Door").interactable, Is.True);
        PressMenu("Hotel Directory/Back");
        PressMenu("Continue_Button");
        yield return ReadyForGuests(null);
        Assert.That(ReadProperty(p, "ActiveSeed"), Is.EqualTo(101));
        Assert.That(ReadProperty(p, "ActiveChapterIndex"), Is.EqualTo(1));
        yield return SceneManager.LoadSceneAsync("MainMenu");
        yield return null;
        string saved = PlayerPrefs.GetString(prefix + "CampaignRecords");
        PressMenu("NewGame_Button");
        PressMenu("Confirmation/Cancel");
        Assert.That(PlayerPrefs.GetString(prefix + "CampaignRecords"), Is.EqualTo(saved));
        PressMenu("NewGame_Button");
        Set(chapters[0], "baseGeneratorSettings", null);
        LogAssert.Expect(LogType.Error, failure);
        PressMenu("Confirmation/Confirm");
        Assert.That(PlayerPrefs.GetString(prefix + "CampaignRecords"), Is.EqualTo(saved));
        Set(chapters[0], "baseGeneratorSettings", settings);
        PressMenu("Confirmation/Confirm");
        Assert.That(ReadProperty(p, "CompletedLevelCount"), Is.Zero);
        Assert.That(PlayerPrefs.GetInt(prefix + "Audio"), Is.EqualTo(42));
        yield return null;
    }

    [UnityTest]
    public IEnumerator DirectoryCompletedAndTenFloorScrolling() => IsolatedCampaign(DirectoryScroll);

    private IEnumerator DirectoryScroll(Component p, string prefix)
    {
        yield return null;
        for (int i = 0; i < 24; i++)
            PlayerPrefs.SetInt(prefix + "LevelStars_" + i, 3);
        RefreshMenu();
        Assert.That(MenuButton("Continue_Button").interactable, Is.False);
        PressMenu("Continue_Button");
        PressMenu("Directory_Button");
        Assert.That(MenuText("Campaign stars"), Is.EqualTo("72 / 120"));
        Assert.That(MenuText("Best"), Does.Contain("Chapter 4   /   Level 6"));
        Assert.That(GameObject.Find("Hotel").GetComponentsInChildren<Button>().Count(x => x.interactable), Is.EqualTo(24));
        PressMenu("Hotel Directory/Back");
        var (catalog, chapters) = DialogueCatalog();
        for (int i = 4; i < 10; i++)
        {
            var extra = Track(UnityEngine.Object.Instantiate(chapters[0]));
            Set(extra, "campaignId", "temporary" + i);
            ((IList)Get(catalog, "chapters")).Add(extra);
        }
        Set(p, "chapterCatalog", catalog);
        PlayerPrefs.SetInt(prefix + "CurrentStoryLevel", 31);
        RefreshMenu();
        PressMenu("Directory_Button");
        yield return null;
        var scroll = GameObject.Find("Floors").GetComponent<ScrollRect>();
        Assert.That(scroll.content.childCount, Is.EqualTo(10));
        Assert.That(scroll.content.GetComponentsInChildren<Button>().Length, Is.EqualTo(60));
        Assert.That(MenuText("Campaign stars"), Is.EqualTo("72 / 300"));
        Assert.That(MenuText("Best"), Does.Contain("Chapter 6   /   Level 2"));
        Assert.That(scroll.verticalNormalizedPosition, Is.InRange(.5f, .65f));
        Assert.That(scroll.horizontal, Is.False);
        Assert.That(MenuButton("Room 10-6/Door").interactable, Is.False);
        Assert.That(GameObject.Find("Room 1-1").transform.position.y, Is.LessThan(GameObject.Find("Room 10-1").transform.position.y));
        Assert.That(GameObject.Find("Room 1-1").transform.position.x, Is.LessThan(GameObject.Find("Room 1-6").transform.position.x));
        foreach (float delta in new[]{100f,-100f})
        {
            scroll.OnScroll(new PointerEventData(EventSystem.current) { scrollDelta = Vector2.up * delta });
            yield return null;
            Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(delta > 0 ? 1f : 0f).Within(.01f));
        }
        Assert.That(MenuText("Best"), Does.Contain("Chapter 6   /   Level 2"));
        PressMenu("Hotel Directory/Back");
    }
}
#endif
