#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public partial class PuzzleGenerationTests
{
    private static object ReadProperty(object target, string name) =>
        target.GetType().GetProperty(name).GetValue(target);

    private static IEnumerator IsolatedCampaign(Func<Component, string, IEnumerator> run)
    {
        var random = UnityEngine.Random.state;
        string prefix = "NoVacancy.Records." + Guid.NewGuid().ToString("N") + ".";
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        var manager = ActiveProgress();
        Set(manager, "campaignSavePrefix", prefix);
        try
        {
            yield return run(manager, prefix);
        }
        finally
        {
            RemoveProgress();
            foreach (var key in new[] { "CampaignRecords", "CurrentStoryLevel", "CurrentPuzzleSeed",
                         "HighestUnlockedLevel", "TutorialCompletion", "Audio" })
                PlayerPrefs.DeleteKey(prefix + key);
            for (int i = 0; i < 60; i++)
                PlayerPrefs.DeleteKey(prefix + "LevelStars_" + i);
            PlayerPrefs.Save();
            UnityEngine.Random.state = random;
        }
        yield return SceneManager.LoadSceneAsync("MainMenu");
    }

    private static string PuzzleJson(Component p) => JsonUtility.ToJson(ReadProperty(p, "CurrentLevelConfig"));

    private static IEnumerator ReadyForGuests(Component previous)
    {
        yield return WaitFor(() => previous == null && ActiveBoard() != null &&
            BoardIdle(ActiveBoard()) && HandCards(ActiveBoard()).Length > 0, "New hand");
    }

    private static IEnumerator SubmitRooms(Component board, Component[] targets)
    {
        foreach (var target in targets)
        {
            var guest = HandCards(board)[0];
            Call(board, "OnGuestCardDropped", guest, target, false, -1);
            yield return WaitFor(() => Occupant(target) == guest && BoardIdle(board), "Guest assignment");
        }
        Call(board, "OnSubmitButtonPressed");
        Assert.That(Get(board, "levelSubmitted"), Is.True);
    }

    private static IEnumerator SubmitOpening(bool perfect)
    {
        var board = ActiveBoard();
        var hand = HandCards(board);
        var rooms = TutorialRooms(board).Where(IsGuestRoom).ToArray();
        var pairs = from a in rooms from b in rooms where a != b
                    let matches = (bool)Call(hand[0], "IsPerfectMatch", a) && (bool)Call(hand[1], "IsPerfectMatch", b)
                    where matches == perfect select new[] { a, b };
        yield return SubmitRooms(board, pairs.First());
    }

    [UnityTest]
    public IEnumerator CampaignReplayPreservesDestinationAndImprovesBest() => IsolatedCampaign(ReplayFlow);

    private static IEnumerator ReplayFlow(Component p, string prefix)
    {
        Assert.That(ReadProperty(p, "CampaignMaximumStars"), Is.EqualTo(120));
        Assert.That(Call(p, "ChapterMaximumStars", 0), Is.EqualTo(30));
        Assert.That(Call(p, "GetLevelState", 0, 1).ToString(), Is.EqualTo("Available"));
        Assert.That(Call(p, "GetLevelState", 0, 2).ToString(), Is.EqualTo("Locked"));
        Assert.That(Call(p, "TryReplay", 0, 2), Is.False);
        Assert.That(Call(p, "TryReplay", -1, 1), Is.False);
        UnityEngine.Random.InitState(102); // Both guests have mismatching rooms as well as a perfect solution.
        Call(p, "StartNewGame");
        var original = PuzzleJson(p);
        var seed = ReadProperty(p, "ActiveSeed");
        Assert.That(Call(p, "SavedSeed", 0, 1), Is.EqualTo(seed));
        Assert.That(Call(p, "TryReplay", 0, 1), Is.False);
        Call(p, "ContinueToNextLevel");
        Assert.That(ReadProperty(p, "ActiveLevelNumber"), Is.EqualTo(1));
        yield return WaitFor(() => IsPlaying(ActiveDialogue()), "Title");
        Call(ActiveDialogue(), "Skip");
        yield return WaitFor(() => Get(ActiveDialogue(), "currentSequence") != null, "Intro");
        Call(ActiveDialogue(), "Skip");
        yield return WaitFor(() => TutorialActive(ActiveTutorial()), "Opening");
        yield return null;
        DialogueCall(ActiveTutorial(), "Skip");
        yield return WaitFor(() => BoardIdle(ActiveBoard()), "Opening ready");
        yield return SubmitOpening(false);
        Assert.That(Call(p, "BestStars", 0, 1), Is.InRange(1, 4));
        Assert.That(Call(p, "GetLevelState", 0, 2).ToString(), Is.EqualTo("Available"));
        Assert.That(ReadProperty(p, "CampaignDestination"), Is.EqualTo((0, 2)));
        var board = ActiveBoard();
        Call(p, "ContinueToNextLevel");
        yield return ReadyForGuests(board);
        string next = PuzzleJson(p);
        var nextSeed = ReadProperty(p, "ActiveSeed");
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        p = ActiveProgress();
        Set(p, "campaignSavePrefix", prefix);
        Call(p, "ContinueGame");
        yield return ReadyForGuests(null);
        Assert.That(PuzzleJson(p), Is.EqualTo(next));
        PlayerPrefs.DeleteKey(prefix + "TutorialCompletion"); // Even unseen lessons must stay suppressed.
        for (int pass = 0; pass < 3; pass++)
        {
            board = ActiveBoard();
            Assert.That(Call(p, "TryReplay", 0, 1), Is.True);
            yield return ReadyForGuests(board);
            Assert.That(ReadProperty(p, "Session").ToString(), Is.EqualTo("Replay"));
            Assert.That(PuzzleJson(p), Is.EqualTo(original));
            Assert.That(ReadProperty(p, "ActiveSeed"), Is.EqualTo(seed));
            Assert.That(QueuedDialogue(p), Is.Empty);
            Assert.That(TutorialActive(ActiveTutorial()), Is.False);
            if (pass == 0)
            {
                board = ActiveBoard();
                Call(p, "RetryCurrentLevel");
                yield return ReadyForGuests(board);
                Assert.That(PuzzleJson(p), Is.EqualTo(original));
                Assert.That(ReadProperty(p, "ActiveSeed"), Is.EqualTo(seed));
                yield return SceneManager.LoadSceneAsync("MainMenu");
            }
            else
            {
                yield return SubmitOpening(pass == 1);
                Assert.That(Call(p, "BestStars", 0, 1), Is.EqualTo(5));
                Assert.That(Call(p, "ChapterStars", 0), Is.EqualTo(5));
                Assert.That(ReadProperty(p, "CampaignStars"), Is.EqualTo(5));
                Call(p, "ContinueToNextLevel");
                yield return WaitFor(() => SceneManager.GetActiveScene().name == "MainMenu", "Replay exit");
            }
            Assert.That(ReadProperty(p, "CompletedLevelCount"), Is.EqualTo(1));
            Assert.That(PlayerPrefs.GetInt(prefix + "CurrentPuzzleSeed"), Is.EqualTo(nextSeed));
            Assert.That(ReadProperty(p, "CampaignDestination"), Is.EqualTo((0, 2)));
            Call(p, "ContinueGame");
            yield return ReadyForGuests(null);
            Assert.That(PuzzleJson(p), Is.EqualTo(next));
        }
        var records = Json("CampaignRecords", PlayerPrefs.GetString(prefix + "CampaignRecords"));
        Assert.That(((IList)Get(records, "levels")).Count, Is.EqualTo(2));
    }

    [UnityTest]
    public IEnumerator LegacyChapterTransitionRetainsHistoryAndReplacementSeed() => IsolatedCampaign(LegacyFlow);

    private static IEnumerator LegacyFlow(Component p, string prefix)
    {
        PlayerPrefs.SetInt(prefix + "CurrentStoryLevel", 5);
        PlayerPrefs.SetInt(prefix + "CurrentPuzzleSeed", 101);
        PlayerPrefs.SetInt(prefix + "LevelStars_0", 3);
        DialogueCall(p, "MarkDialogueCompleted", "ch01_intro");
        Call(p, "ContinueGame");
        yield return ReadyForGuests(null);
        Assert.That(ReadProperty(p, "CompletedLevelCount"), Is.EqualTo(5));
        Assert.That(Call(p, "BestStars", 0, 2), Is.Null);
        Assert.That(Call(p, "SavedSeed", 0, 2), Is.Null);
        Assert.That(Call(p, "SavedSeed", 0, 6), Is.EqualTo(101));
        Assert.That(Call(p, "BestStars", 0, 1), Is.EqualTo(3));
        Call(p, "CompleteCurrentLevel", 1);
        Assert.That(ReadProperty(p, "CampaignDestination"), Is.EqualTo((1, 1)));
        Call(p, "ContinueToNextLevel");
        yield return WaitFor(() => IsPlaying(ActiveDialogue()), "Next chapter story");
        Assert.That(QueuedDialogue(p), Does.Contain("ch02_intro"));
        var board = ActiveBoard();
        Assert.That(Call(p, "TryReplay", 0, 2), Is.True);
        yield return ReadyForGuests(board);
        string replacement = PuzzleJson(p);
        Assert.That(Call(p, "UsesReplacementPuzzle", 0, 2), Is.True);
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        p = ActiveProgress();
        Set(p, "campaignSavePrefix", prefix);
        Assert.That(Call(p, "TryReplay", 0, 2), Is.True);
        yield return ReadyForGuests(null);
        Assert.That(PuzzleJson(p), Is.EqualTo(replacement));
        Assert.That(Call(p, "BestStars", 0, 2), Is.Null);
        Assert.That(ReadProperty(p, "CampaignDestination"), Is.EqualTo((1, 1)));
        Assert.That(PlayerPrefs.GetString(prefix + "TutorialCompletion"), Does.Contain("ch01_intro"));
        Call(p, "ContinueGame");
        yield return WaitFor(() => IsPlaying(ActiveDialogue()), "Interrupted intro resumes");
    }

    [UnityTest]
    public IEnumerator FinalReplayAndAppendedCatalogPreserveOrderedPuzzle() => IsolatedCampaign(FinalFlow);

    private IEnumerator FinalFlow(Component p, string prefix)
    {
        PlayerPrefs.SetInt(prefix + "CurrentStoryLevel", 23);
        PlayerPrefs.SetInt(prefix + "CurrentPuzzleSeed", 1097);
        Call(p, "ContinueGame");
        yield return ReadyForGuests(null);
        string original = PuzzleJson(p);
        var data = Json("CampaignRecords", PlayerPrefs.GetString(prefix + "CampaignRecords"));
        var entry = ((IList)Get(data, "levels")).Cast<object>().Single(r =>
            (string)Get(r, "chapterId") == "ch04" && (int)Get(r, "level") == 6);
        Assert.That(Get(entry, "seed"), Is.EqualTo(1097));
        Assert.That((int)Get(entry, "acceptedAttempt"), Is.GreaterThan(1));
        var guests = (IList)Get(ReadProperty(p, "CurrentLevelConfig"), "guests");
        Assert.That(guests.Cast<object>().SelectMany(g => ((IList)Get(g, "adjacencyPreferences")).Cast<object>())
            .Any(a => !string.IsNullOrEmpty((string)Get(a, "targetGuestName"))), Is.True);
        var board = ActiveBoard();
        yield return SubmitRooms(board, TutorialRooms(board).Where(IsGuestRoom).Take(guests.Count).ToArray());
        Assert.That(ReadProperty(p, "ConfiguredContentCompleted"), Is.True);
        Assert.That(ReadProperty(p, "CampaignDestination"), Is.Null);
        Assert.That(Call(p, "BestStars", 3, 6), Is.InRange(1, 5));
        Call(p, "ContinueToNextLevel");
        yield return WaitFor(() => SceneManager.GetActiveScene().name == "MainMenu", "Final exit");
        Call(p, "ContinueGame");
        yield return null;
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("MainMenu"));
        Assert.That(Call(p, "TryReplay", 3, 6), Is.True);
        yield return ReadyForGuests(null);
        Assert.That(ReadProperty(p, "Session").ToString(), Is.EqualTo("Replay"));
        Assert.That(PuzzleJson(p), Is.EqualTo(original));
        Call(p, "CompleteCurrentLevel", 5);
        Assert.That(ReadProperty(p, "CompletedLevelCount"), Is.EqualTo(24));
        Assert.That(Call(p, "BestStars", 3, 6), Is.EqualTo(5));
        var (catalog, chapters) = DialogueCatalog();
        var extra = Track(UnityEngine.Object.Instantiate(chapters.Last()));
        Set(extra, "campaignId", "fixture");
        Set(extra, "levelCount", 2);
        ((IList)Get(catalog, "chapters")).Add(extra);
        Set(p, "chapterCatalog", catalog);
        Assert.That(ReadProperty(p, "CampaignMaximumStars"), Is.EqualTo(130));
        Assert.That(ReadProperty(p, "ConfiguredContentCompleted"), Is.False);
        Assert.That(ReadProperty(p, "CampaignDestination"), Is.EqualTo((4, 1)));
        Assert.That(Call(p, "GetLevelState", 4, 2).ToString(), Is.EqualTo("Locked"));
    }

    [UnityTest]
    public IEnumerator FailedNewGameAndIncompatibleReplayLeaveRecordsUntouched() => IsolatedCampaign(FailureFlow);

    private IEnumerator FailureFlow(Component p, string prefix)
    {
        var (catalog, chapters) = DialogueCatalog();
        Set(p, "chapterCatalog", catalog);
        PlayerPrefs.SetInt(prefix + "Audio", 42);
        PlayerPrefs.SetInt(prefix + "CurrentStoryLevel", 1);
        PlayerPrefs.SetInt(prefix + "LevelStars_0", 4);
        PlayerPrefs.SetInt(prefix + "HighestUnlockedLevel", 1);
        DialogueCall(p, "MarkDialogueCompleted", "previous");
        Assert.That(Call(p, "TryReplay", 0, 1), Is.True);
        yield return ReadyForGuests(null);
        var current = ReadProperty(p, "CurrentLevelConfig");
        string key = prefix + "CampaignRecords";
        string saved = PlayerPrefs.GetString(key);
        var settings = Get(chapters[0], "baseGeneratorSettings");
        Set(chapters[0], "baseGeneratorSettings", null);
        LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("no base generator settings"));
        Call(p, "StartNewGame");
        Set(chapters[0], "baseGeneratorSettings", settings);
        Assert.That(PlayerPrefs.GetString(key), Is.EqualTo(saved));
        Assert.That(PlayerPrefs.GetString(prefix + "TutorialCompletion"), Does.Contain("previous"));
        var data = Json("CampaignRecords", saved);
        var entries = (IList)Get(data, "levels");
        Set(entries[0], "fingerprint", "incompatible");
        string mismatch = JsonUtility.ToJson(data);
        PlayerPrefs.SetString(key, mismatch);
        LogAssert.Expect(LogType.Error, "Saved puzzle no longer matches generated content. Campaign unchanged.");
        Assert.That(Call(p, "TryReplay", 0, 1), Is.False);
        Assert.That(PlayerPrefs.GetString(key), Is.EqualTo(mismatch));
        entries.Add(entries[0]);
        string duplicate = JsonUtility.ToJson(data);
        PlayerPrefs.SetString(key, duplicate);
        LogAssert.Expect(LogType.Error, "Cannot read campaign records. The saved campaign was left unchanged.");
        Call(p, "ContinueGame");
        Assert.That(PlayerPrefs.GetString(key), Is.EqualTo(duplicate));
        entries.RemoveAt(1);
        Set(entries[0], "seed", 0);
        string incomplete = JsonUtility.ToJson(data);
        PlayerPrefs.SetString(key, incomplete);
        LogAssert.Expect(LogType.Error, "Cannot read campaign records. The saved campaign was left unchanged.");
        Assert.That(Call(p, "TryReplay", 0, 1), Is.False);
        Assert.That(PlayerPrefs.GetString(key), Is.EqualTo(incomplete));
        Assert.That(ReadProperty(p, "CurrentLevelConfig"), Is.SameAs(current));
        PlayerPrefs.SetString(key, saved);
        Call(p, "StartNewGame");
        Assert.That(ReadProperty(p, "CompletedLevelCount"), Is.Zero);
        Assert.That(ReadProperty(p, "CampaignStars"), Is.Zero);
        Assert.That(Call(p, "BestStars", 0, 1), Is.Null);
        Assert.That(PlayerPrefs.HasKey(prefix + "LevelStars_0"), Is.False);
        Assert.That(PlayerPrefs.HasKey(prefix + "TutorialCompletion"), Is.False);
        Assert.That(PlayerPrefs.GetInt(prefix + "Audio"), Is.EqualTo(42));
        Assert.That(ReadProperty(p, "Session").ToString(), Is.EqualTo("Campaign"));
        yield return null;
    }

    [UnityTest]
    public IEnumerator InspectorCannotChangeCampaignRecords() => IsolatedCampaign(InspectorFlow);

    private static IEnumerator InspectorFlow(Component p, string prefix)
    {
        PlayerPrefs.SetInt(prefix + "CurrentStoryLevel", 1);
        Call(p, "ContinueGame");
        yield return ReadyForGuests(null);
        string records = PlayerPrefs.GetString(prefix + "CampaignRecords");
        int seed = PlayerPrefs.GetInt(prefix + "CurrentPuzzleSeed");
        var board = ActiveBoard();
        var chapter = ((IList)Get(LoadChapterCatalog(), "chapters"))[3];
        Call(p, "StartTestLevel", chapter, 6, true, false);
        yield return ReadyForGuests(board);
        Call(p, "CompleteCurrentLevel", 5);
        DialogueCall(p, "MarkDialogueCompleted", "test-only");
        Assert.That(ReadProperty(p, "Session").ToString(), Is.EqualTo("Inspector"));
        Assert.That(Call(p, "TryReplay", 0, 1), Is.False);
        Call(p, "EndPlaytest");
        yield return SceneManager.LoadSceneAsync("MainMenu");
        Assert.That(PlayerPrefs.GetString(prefix + "CampaignRecords"), Is.EqualTo(records));
        Assert.That(PlayerPrefs.GetInt(prefix + "CurrentPuzzleSeed"), Is.EqualTo(seed));
        Assert.That(PlayerPrefs.HasKey(prefix + "TutorialCompletion"), Is.False);
        Assert.That(PlayerPrefs.HasKey(prefix + "LevelStars_23"), Is.False);
    }
}
#endif
