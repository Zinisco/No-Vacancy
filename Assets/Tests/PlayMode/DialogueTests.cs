#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public partial class PuzzleGenerationTests
{
    private ScriptableObject TestDialogue(string text = "Test.")
    {
        var sequence = NewAsset("DialogueSequence");
        var lines = ListOf("DialogueLine");
        if (text != null)
            lines.Add(Json("DialogueLine", "{\"text\":\"" + text + "\"}"));
        Set(sequence, "lines", lines);
        return sequence;
    }

    private object Tutorial(string id, int level, int trigger, int condition, ScriptableObject sequence)
    {
        var tutorial = Activator.CreateInstance(GameType("ChapterTutorial"));
        Set(tutorial, "id", id);
        Set(tutorial, "level", level);
        Set(tutorial, "trigger", Enum.ToObject(GameType("TutorialTrigger"), trigger));
        Set(tutorial, "condition", Enum.ToObject(GameType("TutorialMechanic"), condition));
        Set(tutorial, "sequence", sequence);
        return tutorial;
    }

    private static object DialogueCall(object target, string method, params object[] args) =>
        target.GetType().GetMethod(method, PrivateInstance).Invoke(target, args);

    private static string[] QueuedDialogue(Component progress) =>
        ((IEnumerable)DialogueCall(progress, "GetLevelDialogue")).Cast<object>()
            .Select(entry => (string)Get(entry, "Id")).ToArray();

    private static void SetChapterIntro(object chapter, string id, ScriptableObject sequence)
    {
        Set(chapter, "chapterIntroductionId", id);
        Set(chapter, "chapterIntroduction", sequence);
    }

    private (ScriptableObject Catalog, ScriptableObject[] Chapters) DialogueCatalog()
    {
        var catalog = Track(UnityEngine.Object.Instantiate(LoadChapterCatalog()));
        var chapters = ((IList)Get(catalog, "chapters")).Cast<ScriptableObject>()
            .Select(chapter => Track(UnityEngine.Object.Instantiate(chapter))).ToArray();
        IList entries = (IList)Get(catalog, "chapters");
        for (int i = 0; i < chapters.Length; i++)
        {
            // Each fixture supplies its own IDs, entries and trigger conditions.
            SetChapterIntro(chapters[i], "", null);
            ((IList)Get(chapters[i], "interactiveTutorials")).Clear();
            entries[i] = chapters[i];
        }
        return (catalog, chapters);
    }

    private static Component ActiveDialogue() =>
        (Component)UnityEngine.Object.FindFirstObjectByType(GameType("DialogueManager"));

    private static Component ActiveBoard() =>
        (Component)UnityEngine.Object.FindFirstObjectByType(GameType("GameManager"));

    private static bool IsPlaying(Component dialogue) => dialogue != null &&
        (bool)dialogue.GetType().GetProperty("IsPlaying").GetValue(dialogue);

    private static void RemoveProgress()
    {
        var progress = ActiveProgress();
        if (progress == null)
            return;

        if (progress.GetType().GetProperty("CurrentLevelConfig").GetValue(progress) is UnityEngine.Object puzzle &&
            puzzle != null)
            UnityEngine.Object.DestroyImmediate(puzzle);
        UnityEngine.Object.DestroyImmediate(progress.gameObject);
    }

    [Test]
    public void DialogueResolvesChapterLevelAndMilestoneAgainstTheActualPuzzle()
    {
        var progress = NewManager();
        var (catalog, chapters) = DialogueCatalog();
        var chapter = chapters[0];
        var sequence = TestDialogue();
        SetChapterIntro(chapter, "intro", sequence);
        var entries = (IList)Get(chapter, "tutorials");
        entries.Add(Tutorial("opening-level", 1, 0, 0, sequence));
        entries.Add(Tutorial("opening-milestone", 1, 1, 0, sequence));
        entries.Add(Tutorial("named", 1, 0, 1, sequence));
        entries.Add(Tutorial("milestone-three", 3, 1, 0, sequence));
        entries.Add(Tutorial("empty", 3, 0, 0, TestDialogue(null)));
        entries.Add(Tutorial("missing", 3, 0, 0, null));
        entries.Add(Tutorial("invalid-milestone", 2, 1, 0, sequence));

        Set(progress, "chapterCatalog", catalog);
        Set(progress, "isPlaytest", true);
        Set(progress, "allowLevelDialogue", true);

        var puzzle = NewAsset("LevelConfig");
        Set(progress, "<CurrentLevelConfig>k__BackingField", puzzle);
        Assert.That(QueuedDialogue(progress), Is.EqualTo(new[]
            { "campaign.opening-title-card", "intro", "opening-level", "opening-milestone" }));

        Set(progress, "currentLevelIndex", 1);
        Assert.That(QueuedDialogue(progress), Is.Empty);
        ((IList)Get(puzzle, "guests")).Add(Json("LevelGuestEntry",
            "{\"guestName\":\"Fixture\",\"adjacencyPreferences\":[{\"type\":2,\"targetGuestName\":\"Test neighbor\"}]}"));
        Assert.That(QueuedDialogue(progress), Is.EqualTo(new[] { "named" }));

        Set(progress, "currentLevelIndex", 2);
        Assert.That(QueuedDialogue(progress), Is.EqualTo(new[] { "named", "milestone-three" }));
        DialogueCall(progress, "MarkDialogueCompleted", "named");
        Set(progress, "currentLevelIndex", 3);
        Assert.That(QueuedDialogue(progress), Is.Empty, "An older saved level does not replay earlier milestone dialogue.");
    }

    [Test]
    public void DialogueValidationReportsDuplicateIdsAndBadInspectorReferences()
    {
        var chapter = NewAsset("ChapterConfig");
        var entries = (IList)Get(chapter, "tutorials");
        var sequence = TestDialogue();
        SetChapterIntro(chapter, "shared", sequence);
        entries.Add(Tutorial("shared", 1, 0, 0, sequence));
        entries.Add(Tutorial("invalid", 99, 0, 0, null));
        entries.Add(Tutorial("empty", 1, 0, 0, TestDialogue(null)));
        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Duplicate dialogue ID 'shared'"));
        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("invalid level or milestone"));
        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Dialogue 'invalid' is missing"));
        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Dialogue 'empty' has an empty"));
        DialogueCall(chapter, "ValidateDialogue", new HashSet<string>());
    }

    [UnityTest]
    public IEnumerator DialogueFinishesWithRapidInputAndCancelsWithoutCompletion()
    {
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        var host = Track(new GameObject("Dialogue playback fixture"));
        host.SetActive(false);
        var dialogue = host.AddComponent(GameType("DialogueManager"));
        var story = Track(new GameObject("Story", typeof(CanvasGroup)));
        story.transform.SetParent(host.transform);
        Set(dialogue, "storyRoot", story);
        Set(dialogue, "storyCanvasGroup", story.GetComponent<CanvasGroup>());
        var voice = host.AddComponent<AudioSource>();
        Set(dialogue, "voiceSource", voice);
        host.SetActive(true);
        int completions = 0;
        Action completed = () => completions++;

        Assert.That(Call(dialogue, "Play", null, completed, null, null), Is.False);
        Assert.That(Call(dialogue, "Play", TestDialogue(null), completed, null, null), Is.False);
        var sequence = TestDialogue();
        Assert.That(Call(dialogue, "Play", sequence, completed, null, null), Is.True);
        yield return null;
        DialogueCall(dialogue, "Advance");
        Assert.That(Get(dialogue, "state").ToString(), Is.EqualTo("Closing"));
        do
        {
            for (int i = 0; i < 12; i++)
                DialogueCall(dialogue, "Advance");
            yield return null;
        } while (IsPlaying(dialogue));
        Assert.That(completions, Is.EqualTo(1));
        Assert.That(story.activeSelf, Is.False);

        var title = host.AddComponent(GameType("IntroTextSequenceUI"));
        ((IList)Get(title, "entries")).Add(Json("IntroTextEntry", "{\"text\":\"Fixture\",\"startTime\":0,\"endTime\":0.1}"));
        var shortClip = Track(AudioClip.Create("Short fixture", 480, 1, 48000, false));
        Assert.That(Call(dialogue, "PlayTitleCard", title, voice, shortClip, 0f, completed), Is.True);
        voice.Stop();
        yield return WaitFor(() => !IsPlaying(dialogue), "Stopped short audio cannot stall the title card");
        Assert.That(completions, Is.EqualTo(2));
        Assert.That(Call(dialogue, "PlayTitleCard", title, null, null, 0f, completed), Is.True);
        yield return WaitFor(() => !IsPlaying(dialogue), "The title card has a bounded timeline without audio");
        Assert.That(completions, Is.EqualTo(3));

        Assert.That(Call(dialogue, "Play", sequence, completed, null, null), Is.True);
        Call(dialogue, "Cancel");
        Call(dialogue, "Skip");
        Assert.That(completions, Is.EqualTo(3));
        Assert.That(story.activeSelf, Is.False);
        RemoveProgress();
    }

    [UnityTest]
    public IEnumerator CampaignDialogueHandlesNewGameContinueRetryAndChapterTransitions()
    {
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        var progress = ActiveProgress();
        var (catalog, chapters) = DialogueCatalog();
        var sequence = TestDialogue();
        SetChapterIntro(chapters[0], "first-intro", sequence);
        ((IList)Get(chapters[0], "tutorials")).Add(Tutorial("opening-lesson", 1, 0, 0, sequence));
        SetChapterIntro(chapters[1], "second-intro", sequence);

        string prefix = "NoVacancy.DialogueTests." + Guid.NewGuid().ToString("N") + ".";
        string completionKey = prefix + "TutorialCompletion";
        Set(progress, "chapterCatalog", catalog);
        Set(progress, "campaignSavePrefix", prefix);
        DialogueCall(progress, "MarkDialogueCompleted", "first-intro");
        DialogueCall(progress, "MarkDialogueCompleted", "old-entry");
        try
        {
            Call(progress, "StartNewGame");
            yield return WaitFor(() => IsPlaying(ActiveDialogue()), "New Game begins the title card");
            Assert.That(PlayerPrefs.HasKey(completionKey), Is.False);
            Assert.That(QueuedDialogue(progress), Is.EqualTo(new[]
                { "campaign.opening-title-card", "first-intro", "opening-lesson" }));

            var dialogue = ActiveDialogue();
            var board = ActiveBoard();
            var pause = (Component)UnityEngine.Object.FindFirstObjectByType(GameType("PauseMenuController"));
            Call(pause, "TogglePauseGame");
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That((bool)pause.GetType().GetProperty("IsPaused").GetValue(pause), Is.False);
            var room = ((IList)Get(board, "roomSlots")).Cast<Component>()
                .First(r => (bool)r.GetType().GetProperty("CanAcceptGuest").GetValue(r));
            Call(board, "OnRoomLeftClicked", room);
            Assert.That(Get(board, "selectedRoomSlot"), Is.Null);
            Assert.That(HandCards(board), Is.Empty);

            // Activate the Skip control that is installed in the real GameScene canvas.
            var overlay = (Canvas)Get(dialogue, "overlayCanvas");
            Assert.That(overlay.gameObject.activeInHierarchy, Is.True);
            overlay.GetComponentInChildren<Button>().onClick.Invoke();
            yield return WaitFor(() => ReferenceEquals(Get(dialogue, "currentSequence"), sequence), "Chapter intro after title");
            Assert.That(HandCards(board), Is.Empty);
            yield return WaitFor(() => Get(dialogue, "state").ToString() == "Ready", "First intro ready");
            DialogueCall(dialogue, "Advance");
            yield return WaitFor(() => PlayerPrefs.GetString(completionKey).Contains("first-intro") && IsPlaying(dialogue),
                "The next lesson plays after natural completion");
            Assert.That(HandCards(board), Is.Empty);

            // Changing scenes mid-lesson cancels it. Continue must keep the seed and resume only the unseen lesson.
            int seed = (int)Get(progress, "currentPuzzleSeed");
            yield return SceneManager.LoadSceneAsync("MainMenu");
            Assert.That(PlayerPrefs.GetString(completionKey), Does.Not.Contain("opening-lesson"));
            Call(progress, "ContinueGame");
            yield return WaitFor(() => IsPlaying(ActiveDialogue()), "Resume an interrupted lesson");
            Assert.That((int)Get(progress, "currentPuzzleSeed"), Is.EqualTo(seed));
            Assert.That(QueuedDialogue(progress), Is.EqualTo(new[] { "opening-lesson" }));

            dialogue = ActiveDialogue();
            board = ActiveBoard();
            Call(dialogue, "Skip");
            Assert.That(HandCards(board), Is.Empty, "Dismissing input must not be handed to the board immediately.");
            yield return WaitFor(() => HandCards(board).Length == 2 && !(bool)Get(board, "isBusy"), "Draw opening hand");
            var hand = HandCards(board);
            DialogueCall(board, "StartGame");
            Assert.That(HandCards(board), Is.EqualTo(hand));
            Assert.That((int)Get(board, "nextCardId"), Is.EqualTo(2));

            var currentPuzzle = progress.GetType().GetProperty("CurrentLevelConfig").GetValue(progress);
            Call(progress, "RetryCurrentLevel");
            yield return WaitFor(() => board == null && ActiveBoard() != null, "Retry scene");
            Assert.That(QueuedDialogue(progress), Is.Empty);
            Assert.That(progress.GetType().GetProperty("CurrentLevelConfig").GetValue(progress), Is.SameAs(currentPuzzle));
            Call(progress, "ContinueGame");
            Assert.That(QueuedDialogue(progress), Is.Empty, "Both completed and skipped entries stay dismissed.");

            // Simulate a save from the previous version, containing only the original level and seed keys.
            PlayerPrefs.DeleteKey(completionKey);
            PlayerPrefs.DeleteKey(prefix + "CampaignRecords");
            PlayerPrefs.SetInt(prefix + "CurrentStoryLevel", 5);
            PlayerPrefs.SetInt(prefix + "CurrentPuzzleSeed", 101);
            Call(progress, "ContinueGame");
            Assert.That(QueuedDialogue(progress), Is.Empty);
            Assert.That((int)Get(progress, "currentPuzzleSeed"), Is.EqualTo(101));
            yield return null;
            Call(progress, "CompleteCurrentLevel", 1);
            Call(progress, "ContinueToNextLevel");
            Assert.That(QueuedDialogue(progress), Is.EqualTo(new[] { "second-intro" }));
            yield return WaitFor(() => IsPlaying(ActiveDialogue()), "Chapter 2 intro");
        }
        finally
        {
            RemoveProgress();
            foreach (string key in new[] { "CurrentStoryLevel", "CurrentPuzzleSeed", "TutorialCompletion", "CampaignRecords", "HighestUnlockedLevel", "LevelStars_5" })
                PlayerPrefs.DeleteKey(prefix + key);
            PlayerPrefs.Save();
        }
        yield return SceneManager.LoadSceneAsync("MainMenu");
    }

    [UnityTest]
    public IEnumerator InspectorPlaytestCanPreviewLaterChapterIntroWithoutWritingCampaignCompletion()
    {
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        var progress = ActiveProgress();
        var (catalog, chapters) = DialogueCatalog();
        var sequence = TestDialogue();
        SetChapterIntro(chapters[1], "preview-intro", sequence);
        ((IList)Get(chapters[1], "tutorials")).Add(Tutorial("milestone", 3, 1, 0, sequence));
        Set(progress, "chapterCatalog", catalog);
        string prefix = "NoVacancy.DialogueTests." + Guid.NewGuid().ToString("N") + ".";
        Set(progress, "campaignSavePrefix", prefix);
        string key = prefix + "TutorialCompletion";
        string existing = "{\"ids\":[\"preview-intro\"]}";
        PlayerPrefs.SetString(key, existing);
        try
        {
            Call(progress, "StartTestLevel", chapters[1], 3, false, true);
            Assert.That(QueuedDialogue(progress), Is.EqualTo(new[] { "preview-intro", "milestone" }));
            yield return WaitFor(() => IsPlaying(ActiveDialogue()), "Inspector preview");
            Call(ActiveDialogue(), "Skip");
            yield return WaitFor(() => QueuedDialogue(progress).SequenceEqual(new[] { "milestone" }), "Preview dismissed in memory");
            Assert.That(PlayerPrefs.GetString(key), Is.EqualTo(existing));

            Call(progress, "StartTestLevel", chapters[1], 3, true, true);
            Assert.That(QueuedDialogue(progress), Is.Empty);
            Assert.That(PlayerPrefs.GetString(key), Is.EqualTo(existing));
            yield return null;
        }
        finally
        {
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
            RemoveProgress();
        }
        yield return SceneManager.LoadSceneAsync("MainMenu");
    }
}
#endif
