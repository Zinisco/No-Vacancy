#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public partial class PuzzleGenerationTests
{
    private const string EndingId = "tests.ending";

    private static void FinalCheckpoint(string prefix)
    {
        PlayerPrefs.SetInt(prefix + "CurrentStoryLevel", 23);
        PlayerPrefs.SetInt(prefix + "CurrentPuzzleSeed", 1097);
        PlayerPrefs.SetInt(prefix + "LevelStars_0", 4);
    }

    private static void SetEnding(Object catalog, Object sequence)
    {
        Set(catalog, "completionChapterId", "ch04");
        Set(catalog, "narrativeEnding", true);
        Set(catalog, "endingDialogueId", EndingId);
        Set(catalog, "endingDialogue", sequence);
        Set(catalog, "completionHeading", "Fixture complete");
    }

    private static IEnumerator SummaryReady() =>
        WaitFor(() => GameObject.Find("Completion Summary") != null, "Summary");

    [UnityTest]
    public IEnumerator ActCompletionRetryAndReplayNavigation() => IsolatedCampaign(ActCompletion);

    private static IEnumerator ActCompletion(Component p, string prefix)
    {
        FinalCheckpoint(prefix);
        Call(p, "ContinueGame");
        yield return ReadyForGuests(null);
        var board = ActiveBoard();
        string puzzle = PuzzleJson(p);
        Call(p, "CompleteCurrentLevel", 2);
        Call(p, "RetryCurrentLevel");
        yield return ReadyForGuests(board);
        Assert.That(PuzzleJson(p), Is.EqualTo(puzzle));
        Call(p, "CompleteCurrentLevel", 1);
        Assert.That(ReadProperty(p, "NarrativeCampaignCompleted"), Is.False);
        Call(p, "ContinueToNextLevel");
        Call(p, "ContinueToNextLevel");
        yield return SummaryReady();
        Assert.That(MenuText("Completion Summary/Heading"), Is.EqualTo("Act I Complete"));
        Assert.That(MenuText("Statistics/Levels"), Is.EqualTo("24 / 24"));
        Assert.That(MenuText("Statistics/Stars"), Is.EqualTo("6 / 120"));
        Assert.That(Call(p, "BestStars", 0, 2), Is.Null);
        PressMenu("Completion Summary/Directory");
        Assert.That(MenuText("Best"), Does.Contain("Chapter 4   /   Level 6"));
        Assert.That(GameObject.Find("Hotel").GetComponentsInChildren<Button>().Count(b => b.interactable), Is.EqualTo(24));
        PressMenu("Hotel Directory/Launch");
        yield return ReadyForGuests(null);
        Assert.That(PuzzleJson(p), Is.EqualTo(puzzle));
        Call(p, "CompleteCurrentLevel", 5);
        Call(p, "ContinueToNextLevel");
        yield return WaitFor(() => GameObject.Find("Hotel Directory") != null, "Replay exits to Directory");
        Assert.That(GameObject.Find("Completion Summary"), Is.Null);
        Assert.That(MenuText("Best"), Does.Contain("Best 5"));
        PressMenu("Hotel Directory/Back");
        Assert.That(MenuButton("Continue_Button").interactable, Is.False);
        PressMenu("NewGame_Button");
        PressMenu("Confirmation/Cancel");
    }

    [UnityTest]
    public IEnumerator EndingInterruptionReplayAndTransactionalReset() => IsolatedCampaign(EndingRecovery);

    private IEnumerator EndingRecovery(Component p, string prefix)
    {
        var (catalog, chapters) = DialogueCatalog();
        SetEnding(catalog, TestDialogue());
        Set(p, "chapterCatalog", catalog);
        FinalCheckpoint(prefix);
        Call(p, "ContinueGame");
        yield return ReadyForGuests(null);
        Call(p, "CompleteCurrentLevel", 3);
        Assert.That(ReadProperty(p, "NarrativeCampaignCompleted"), Is.True);
        Call(p, "ContinueToNextLevel");
        yield return WaitFor(() => IsPlaying(ActiveDialogue()), "Ending dialogue");
        Assert.That(HandCards(ActiveBoard()), Is.Empty);
        string records = PlayerPrefs.GetString(prefix + "CampaignRecords");
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        p = ActiveProgress();
        Set(p, "campaignSavePrefix", prefix);
        Set(p, "chapterCatalog", catalog);
        yield return null;
        RefreshMenu();
        Assert.That(PlayerPrefs.GetString(prefix + "CampaignRecords"), Is.EqualTo(records));
        Assert.That(MenuText("Continue_Button/Text (TMP)"), Is.EqualTo("Resume Ending"));
        PressMenu("Directory_Button");
        PressMenu("Hotel Directory/Launch");
        yield return ReadyForGuests(null);
        Call(p, "CompleteCurrentLevel", 1);
        Call(p, "ContinueToNextLevel");
        yield return WaitFor(() => GameObject.Find("Hotel Directory") != null, "Replay bypasses ending");
        Assert.That(PlayerPrefs.GetString(prefix + "TutorialCompletion"), Does.Not.Contain(EndingId));
        PressMenu("Hotel Directory/Back");
        PressMenu("Continue_Button");
        yield return WaitFor(() => IsPlaying(ActiveDialogue()), "Resume without generating a level");
        Assert.That(HandCards(ActiveBoard()), Is.Empty);
        Call(ActiveDialogue(), "Skip");
        yield return SummaryReady();
        Assert.That(MenuText("Completion Summary/Heading"), Is.EqualTo("Fixture complete"));
        PressMenu("Completion Summary/Menu");
        Assert.That(MenuButton("Continue_Button").interactable, Is.False);
        Assert.That(PlayerPrefs.GetString(prefix + "TutorialCompletion"), Does.Contain(EndingId));
        Assert.That(DialogueCall(p, "ResumeEnding"), Is.False);
        var settings = Get(chapters[0], "baseGeneratorSettings");
        Set(chapters[0], "baseGeneratorSettings", null);
        LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("no base generator settings"));
        Call(p, "StartNewGame");
        Assert.That(PlayerPrefs.GetString(prefix + "TutorialCompletion"), Does.Contain(EndingId));
        Set(chapters[0], "baseGeneratorSettings", settings);
        Call(p, "StartNewGame");
        Assert.That(PlayerPrefs.GetString(prefix + "TutorialCompletion"), Does.Not.Contain(EndingId));
        yield return null;
    }

    [UnityTest]
    public IEnumerator EndingNaturalFinishAndOptionalContent() => IsolatedCampaign(EndingVariants);

    private IEnumerator EndingVariants(Component p, string prefix)
    {
        var (catalog, _) = DialogueCatalog();
        Set(p, "chapterCatalog", catalog);
        FinalCheckpoint(prefix);
        foreach (var sequence in new[] { null, TestDialogue(null), TestDialogue("Fixture") })
        {
            SetEnding(catalog, sequence);
            PlayerPrefs.DeleteKey(prefix + "CampaignRecords");
            PlayerPrefs.DeleteKey(prefix + "LevelStars_23");
            Call(p, "ContinueGame");
            yield return ReadyForGuests(null);
            Call(p, "CompleteCurrentLevel", 2);
            Call(p, "ContinueToNextLevel");
            if (sequence != null && (bool)ReadProperty(sequence, "HasPlayableLines"))
            {
                yield return WaitFor(() => IsPlaying(ActiveDialogue()), "Playable ending without voice");
                yield return new WaitForSecondsRealtime(.5f);
                DialogueCall(ActiveDialogue(), "Advance");
            }
            yield return SummaryReady();
            PressMenu("Completion Summary/Menu");
        }
        Assert.That(PlayerPrefs.GetString(prefix + "TutorialCompletion"), Does.Contain(EndingId));
    }

    [UnityTest]
    public IEnumerator ExpansionRestoresContinueAndStory() => IsolatedCampaign(Expansion);

    private IEnumerator Expansion(Component p, string prefix)
    {
        var (catalog, chapters) = DialogueCatalog();
        Set(p, "chapterCatalog", catalog);
        FinalCheckpoint(prefix);
        Call(p, "ContinueGame");
        yield return ReadyForGuests(null);
        Call(p, "CompleteCurrentLevel", 4);
        Call(p, "ContinueToNextLevel");
        yield return SummaryReady();
        PressMenu("Completion Summary/Menu");
        var extra = Track(Object.Instantiate(chapters.Last()));
        Set(extra, "campaignId", "temporary");
        SetChapterIntro(extra, "appended-intro", TestDialogue());
        ((IList)Get(catalog, "chapters")).Add(extra);
        RefreshMenu();
        Assert.That(MenuButton("Continue_Button").interactable, Is.True);
        Assert.That(ReadProperty(p, "CompletedLevelCount"), Is.EqualTo(24));
        Assert.That(Call(p, "SavedSeed", 3, 6), Is.EqualTo(1097));
        Assert.That(Call(p, "BestStars", 3, 6), Is.EqualTo(4));
        Assert.That(Call(p, "GetLevelState", 4, 1).ToString(), Is.EqualTo("Available"));
        Assert.That(Call(p, "GetLevelState", 4, 2).ToString(), Is.EqualTo("Locked"));
        Assert.That(ReadProperty(p, "CampaignMaximumStars"), Is.EqualTo(150));
        PressMenu("Continue_Button");
        yield return WaitFor(() => IsPlaying(ActiveDialogue()), "Appended intro");
        Assert.That(QueuedDialogue(p), Does.Contain("appended-intro"));
    }
    [UnityTest]
    public IEnumerator InspectorEndingIsIsolated() => IsolatedCampaign(InspectorEnding);

    private IEnumerator InspectorEnding(Component p, string prefix)
    {
        var (catalog, chapters) = DialogueCatalog();
        SetEnding(catalog, TestDialogue());
        Set(p, "chapterCatalog", catalog);
        FinalCheckpoint(prefix);
        Call(p, "StartTestLevel", chapters.Last(), 6, true, false);
        yield return ReadyForGuests(null);
        Call(p, "CompleteCurrentLevel", 5);
        Call(p, "ContinueToNextLevel");
        yield return null;
        Assert.That(ReadProperty(p, "NarrativeCampaignCompleted"), Is.False);
        Assert.That(DialogueCall(p, "ResumeEnding"), Is.False);
        Assert.That(IsPlaying(ActiveDialogue()), Is.False);
        Assert.That(PlayerPrefs.HasKey(prefix + "CampaignRecords"), Is.False);
        Assert.That(PlayerPrefs.HasKey(prefix + "TutorialCompletion"), Is.False);
        Assert.That(PlayerPrefs.GetInt(prefix + "CurrentPuzzleSeed"), Is.EqualTo(1097));
        Call(p, "EndPlaytest");
        yield return SceneManager.LoadSceneAsync("MainMenu");
    }
}
#endif
