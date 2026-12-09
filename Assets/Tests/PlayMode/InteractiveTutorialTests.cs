#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public partial class PuzzleGenerationTests
{
    private static Component ActiveTutorial() =>
        (Component)UnityEngine.Object.FindFirstObjectByType(GameType("TutorialController"));

    private static int TutorialStep(Component tutorial) => (int)Get(tutorial, "stepIndex");
    private static bool TutorialActive(Component tutorial) => tutorial != null &&
        (bool)tutorial.GetType().GetProperty("Active", PrivateInstance).GetValue(tutorial);
    private static bool BoardIdle(Component board) => !(bool)Get(board, "isBusy");
    private static Component[] TutorialRooms(Component board) => ((IList)Get(board, "roomSlots")).Cast<Component>().ToArray();
    private static bool IsGuestRoom(Component room) =>
        (bool)room.GetType().GetProperty("CanAcceptGuest").GetValue(room);
    private static Component Occupant(Component room) =>
        (Component)room.GetType().GetProperty("CurrentCard").GetValue(room);

    private static void PreviewOnNextGameScene(ScriptableObject sequence)
    {
        void Attach(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "GameScene")
                return;
            SceneManager.sceneLoaded -= Attach;
            Set(ActiveBoard(), "playtestTutorialPreview", sequence);
        }
        SceneManager.sceneLoaded += Attach;
    }

    private ScriptableObject InteractiveSequence(string id, params int[] completions)
    {
        var sequence = NewAsset("TutorialSequence");
        Set(sequence, "id", id);
        var steps = (IList)Get(sequence, "steps");
        foreach (var completion in completions)
            steps.Add(Json("InteractiveTutorialStep", $"{{\"text\":\"Fixture\",\"completion\":{completion},\"interaction\":{(completion == 0 ? 0 : 1)}}}"));
        return sequence;
    }

    private static object AddInteractive(ScriptableObject chapter, ScriptableObject sequence, int level, int condition = 0)
    {
        var entry = Json("InteractiveTutorialEntry", $"{{\"level\":{level},\"condition\":{condition}}}");
        Set(entry, "sequence", sequence);
        ((IList)Get(chapter, "interactiveTutorials")).Add(entry);
        return entry;
    }

    [Test]
    public void InteractiveEligibilityUsesAcceptedPuzzleStableIdsAndCampaignIsolation()
    {
        var progress = NewManager();
        var (catalog, chapters) = DialogueCatalog();
        var sequence = InteractiveSequence("interactive-named", 0);
        AddInteractive(chapters[3], sequence, 1, condition: 1);
        var preview = InteractiveSequence("interactive-preview", 0);
        Set(progress, "chapterCatalog", catalog);
        Set(progress, "currentChapterIndex", 3);
        Set(progress, "currentLevelIndex", 1);
        var puzzle = NewAsset("LevelConfig");
        Set(progress, "<CurrentLevelConfig>k__BackingField", puzzle);

        string prefix = "NoVacancy.InteractiveTests." + Guid.NewGuid().ToString("N") + ".";
        string key = prefix + "TutorialCompletion";
        Set(progress, "campaignSavePrefix", prefix);
        object[] Entries() => ((IEnumerable)DialogueCall(progress, "GetInteractiveTutorials", preview)).Cast<object>().ToArray();
        try
        {
            Assert.That(Entries(), Is.Empty);
            Assert.That(PlayerPrefs.HasKey(key), Is.False);
            ((IList)Get(puzzle, "guests")).Add(Json("LevelGuestEntry",
                "{\"adjacencyPreferences\":[{\"type\":2,\"targetGuestName\":\"Fixture\"}]}"));
            Assert.That(Entries().Length, Is.EqualTo(1));
            DialogueCall(progress, "MarkDialogueCompleted", "interactive-named");
            Assert.That(Entries(), Is.Empty);
            var campaignSave = PlayerPrefs.GetString(key);
            Set(progress, "isPlaytest", true);
            Assert.That(Entries().Length, Is.EqualTo(2));
            DialogueCall(progress, "MarkDialogueCompleted", "interactive-preview");
            Assert.That(Entries().Length, Is.EqualTo(1));
            Assert.That(PlayerPrefs.GetString(key), Is.EqualTo(campaignSave));
            Set(progress, "suppressInteractiveTutorials", true);
            Assert.That(Entries(), Is.Empty);
        }
        finally
        {
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
    }

    [UnityTest]
    public IEnumerator OpeningPreviewObservesCommittedPlacementsAndSubmission()
    {
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        var progress = ActiveProgress();
        var preview = AssetDatabase.LoadAssetAtPath("Assets/Editor/TutorialFixtures/Opening Tutorial Preview.asset", GameType("TutorialSequence")) as ScriptableObject;
        Assert.That(preview, Is.Not.Null);
        var (catalog, chapters) = DialogueCatalog();
        var temporaryIntro = TestDialogue("Temporary chapter intro fixture.");
        SetChapterIntro(chapters[0], "test-interactive-chapter-intro", temporaryIntro);
        Set(progress, "chapterCatalog", catalog);
        PreviewOnNextGameScene(preview);
        Set(progress, "isPlaytest", true);
        DialogueCall(progress, "LoadGeneratedLevel", 0, 0, 101, true, false);
        yield return WaitFor(() => IsPlaying(ActiveDialogue()), "Story title before the tutorial");
        Assert.That(ActiveTutorial(), Is.Null);
        Assert.That(HandCards(ActiveBoard()), Is.Empty);
        Call(ActiveDialogue(), "Skip");
        yield return WaitFor(() => IsPlaying(ActiveDialogue()) &&
            ReferenceEquals(Get(ActiveDialogue(), "currentSequence"), temporaryIntro), "Chapter intro follows the title");
        Assert.That(ActiveTutorial(), Is.Null);
        Assert.That(HandCards(ActiveBoard()), Is.Empty);
        Call(ActiveDialogue(), "Skip");
        yield return WaitFor(() => TutorialActive(ActiveTutorial()), "Opening tutorial after reception");
        var tutorial = ActiveTutorial();
        var board = ActiveBoard();
        yield return null;
        Assert.That(HandCards(board).Length, Is.EqualTo(2));
        Assert.That(Call(ActiveDialogue(), "Play", TestDialogue(), null, null, null), Is.False);
        Assert.That((int)Get(tutorial, "arrivalCount"), Is.Zero);
        var first = HandCards(board)[0];
        var rooms = TutorialRooms(board);
        var open = rooms.Where(IsGuestRoom).ToArray();

        Call(board, "OnGuestCardLeftClicked", first);
        Assert.That(Get(board, "selectedCard"), Is.Null, "Inspection does not select or move the card.");
        Call(board, "OnGuestCardDropped", first, open[0], false, -1);
        Assert.That(Occupant(open[0]), Is.Null);
        DialogueCall(tutorial, "Next");
        yield return null;
        Call(board, "OnGuestCardDropped", first, rooms.First(r => !IsGuestRoom(r)), false, -1);
        yield return WaitFor(() => BoardIdle(board), "Rejected placement");
        Assert.That(TutorialStep(tutorial), Is.EqualTo(1));
        Assert.That((int)Get(tutorial, "placementCount"), Is.Zero);
        Call(board, "OnGuestCardDropped", first, open[0], false, -1);
        yield return WaitFor(() => TutorialStep(tutorial) == 2, "Successful placement advances");
        Assert.That(Get(tutorial, "lastPlaced"), Is.SameAs(first));
        Assert.That(((IList)Get(tutorial, "targets")).Count, Is.Positive, "The placed guest's expression is highlighted.");
        var emote = Get(first, "emoteUI");
        yield return new WaitForSecondsRealtime(2.7f);
        Assert.That(((Image)Get(emote, "emoteImage")).enabled, Is.True, "The expression remains visible while the player reads.");
        yield return null;
        DialogueCall(tutorial, "Next");
        yield return null;
        DialogueCall(tutorial, "Next");
        yield return null;
        Call(board, "OnSubmitButtonPressed");
        Assert.That(Get(board, "levelSubmitted"), Is.False);
        Call(board, "OnGuestCardDropped", first, open[0], false, -1);
        yield return WaitFor(() => BoardIdle(board), "Return to original room");
        Assert.That((int)Get(tutorial, "placementCount"), Is.EqualTo(1));
        Call(board, "OnGuestCardDropped", HandCards(board)[0], open[1], false, -1);
        yield return WaitFor(() => TutorialStep(tutorial) == 5, "All guests assigned");
        yield return null;
        Call(board, "OnSubmitButtonPressed");
        Assert.That(Get(board, "levelSubmitted"), Is.True);
        Assert.That(TutorialActive(tutorial), Is.False);
        Assert.That(((IEnumerable)Get(progress, "playtestDialogueSeen")).Cast<string>(), Does.Contain("preview.opening-interactive"));
        Assert.That(((IList)Get(tutorial, "targets")).Count, Is.Zero);
        Call(progress, "EndPlaytest");
        yield return SceneManager.LoadSceneAsync("MainMenu");
    }

    [UnityTest]
    public IEnumerator RefillAdvancesOnlyOnNewDrawAndSkipCancelsDrag()
    {
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        var progress = ActiveProgress();
        var (catalog, chapters) = DialogueCatalog();
        Set(progress, "chapterCatalog", catalog);
        Set(progress, "isPlaytest", true);
        var firstTutorial = InteractiveSequence("test-arrival", 3);
        var secondTutorial = InteractiveSequence("test-next", 1);
        AddInteractive(chapters[3], firstTutorial, 6);
        AddInteractive(chapters[3], secondTutorial, 6);
        DialogueCall(progress, "LoadGeneratedLevel", 3, 5, 1097, false, false);

        yield return WaitFor(() => TutorialActive(ActiveTutorial()), "Arrival tutorial waiting");
        var board = ActiveBoard();
        var tutorial = ActiveTutorial();
        var hand = Get(board, "handManager");
        int threshold = (int)hand.GetType().GetProperty("RefillThreshold").GetValue(hand);
        Assert.That((int)Get(tutorial, "arrivalCount"), Is.Zero);
        var card = HandCards(board)[0];
        var room = TutorialRooms(board).First(IsGuestRoom);
        Set(hand, "refillThreshold", 0);
        Call(board, "OnGuestCardDropped", card, room, false, -1);
        yield return WaitFor(() => BoardIdle(board), "Placement without a draw");
        Call(board, "OnGuestCardRightClicked", card);
        yield return WaitFor(() => BoardIdle(board), "Existing guest returns");
        Assert.That((int)Get(tutorial, "arrivalCount"), Is.Zero);
        Assert.That(TutorialActive(tutorial), Is.True);
        Set(hand, "refillThreshold", threshold);
        Call(board, "OnGuestCardDropped", card, room, false, -1);
        yield return WaitFor(() => (int)Get(tutorial, "arrivalCount") == 1 &&
            ((IEnumerable)Get(progress, "playtestDialogueSeen")).Cast<string>().Contains("test-arrival"),
            "Only the automatic new-card draw completes the first tutorial");
        yield return WaitFor(() => TutorialActive(tutorial), "Second tutorial follows");
        yield return null;

        var next = HandCards(board)[0];
        var originalParent = next.transform.parent;
        var pointer = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
            { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left };
        Call(next, "OnBeginDrag", pointer);
        Assert.That(Get(board, "draggingCard"), Is.SameAs(next));
        DialogueCall(tutorial, "Skip");
        Assert.That(Get(board, "draggingCard"), Is.Null);
        Assert.That(next.transform.parent, Is.SameAs(originalParent));
        Assert.That(TutorialActive(tutorial), Is.False);
        var pause = (Component)UnityEngine.Object.FindFirstObjectByType(GameType("PauseMenuController"));
        Call(pause, "TogglePauseGame");
        Assert.That(Time.timeScale, Is.EqualTo(1f));
        yield return null;
        yield return null;
        Call(pause, "TogglePauseGame");
        Assert.That(Time.timeScale, Is.Zero);
        Call(pause, "TogglePauseGame");
        Assert.That(Time.timeScale, Is.EqualTo(1f));
        Call(progress, "EndPlaytest");
        yield return SceneManager.LoadSceneAsync("MainMenu");
    }
    [UnityTest]
    public IEnumerator MissingTargetFallsBackAndRetrySuppressesUnfinishedTutorial()
    {
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        var progress = ActiveProgress();
        var (catalog, chapters) = DialogueCatalog();
        Set(progress, "chapterCatalog", catalog);
        Set(progress, "isPlaytest", true);
        var missing = InteractiveSequence("test-missing", 1);
        var firstStep = ((IList)Get(missing, "steps"))[0];
        Set(firstStep, "requireTarget", true);
        ((IList)Get(firstStep, "targets")).Add(Json("TutorialTarget", "{\"kind\":8,\"trait\":6,\"part\":1}"));
        AddInteractive(chapters[0], missing, 1);
        var already = InteractiveSequence("test-already-assigned", 2);
        AddInteractive(chapters[0], already, 1);
        DialogueCall(progress, "LoadGeneratedLevel", 0, 0, 101, false, false);

        yield return WaitFor(() => TutorialActive(ActiveTutorial()), "Missing target tutorial");
        var tutorial = ActiveTutorial();
        var board = ActiveBoard();
        yield return WaitFor(() => (bool)Get(tutorial, "missingTarget"), "Manual recovery for missing target");
        yield return null;
        DialogueCall(tutorial, "Next");
        // Finish any placements before the next lesson starts, to cover an already satisfied condition.
        ((Behaviour)tutorial).enabled = false;
        var rooms = TutorialRooms(board).Where(IsGuestRoom).ToArray();
        for (int i = 0; i < 2; i++)
        {
            Call(board, "OnGuestCardDropped", HandCards(board)[0], rooms[i], false, -1);
            yield return WaitFor(() => BoardIdle(board), "Place guest");
        }
        ((Behaviour)tutorial).enabled = true;
        yield return WaitFor(() => SeenInteractive(progress, "test-already-assigned"), "Already satisfied lesson completes");

        var interrupted = InteractiveSequence("test-interrupted", 0);
        AddInteractive(chapters[0], interrupted, 1);
        DialogueCall(progress, "LoadGeneratedLevel", 0, 0, 101, false, false);
        yield return WaitFor(() => board == null && TutorialActive(ActiveTutorial()), "Unseen lesson starts");
        board = ActiveBoard();
        var puzzle = progress.GetType().GetProperty("CurrentLevelConfig").GetValue(progress);
        Call(progress, "RetryCurrentLevel");
        yield return WaitFor(() => board == null && ActiveBoard() != null && BoardIdle(ActiveBoard()), "Retry opens the same puzzle");
        Assert.That(ActiveTutorial(), Is.Null);
        Assert.That(SeenInteractive(progress, "test-interrupted"), Is.False);
        Assert.That(progress.GetType().GetProperty("CurrentLevelConfig").GetValue(progress), Is.SameAs(puzzle));
        DialogueCall(progress, "LoadGeneratedLevel", 0, 0, 101, false, false);
        yield return WaitFor(() => TutorialActive(ActiveTutorial()), "Interrupted lesson remains eligible");
        yield return null;
        DialogueCall(ActiveTutorial(), "Skip");
        Assert.That(SeenInteractive(progress, "test-interrupted"), Is.True);
        Call(progress, "EndPlaytest");
        yield return SceneManager.LoadSceneAsync("MainMenu");
    }

    private static bool SeenInteractive(Component progress, string id) =>
        ((IEnumerable)Get(progress, "playtestDialogueSeen")).Cast<string>().Contains(id);

    [UnityTest]
    public IEnumerator ContextualTargetsResolveLiveIconsAndSharedNeighborRules()
    {
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        var progress = ActiveProgress();
        Set(progress, "isPlaytest", true);
        PreviewOnNextGameScene(InteractiveSequence("test-targets", 1, 0));
        DialogueCall(progress, "LoadGeneratedLevel", 3, 5, 1097, false, false);
        yield return WaitFor(() => TutorialActive(ActiveTutorial()), "Three floor target fixture");
        var board = ActiveBoard();
        var tutorial = ActiveTutorial();
        var pet = HandCards(board)[0];
        var actual = Json("LevelGuestEntry",
            "{\"preferredTraits\":[11],\"preferredFloorPreferences\":[0],\"behaviorTraits\":[2],\"requirements\":[0,1],\"adjacencyPreferences\":[{\"type\":2,\"targetGuestName\":\"Fixture\"}]}");
        Call(pet, "SetPreferredTraits", Get(actual, "preferredTraits"));
        Call(pet, "SetPreferredFloorPreferences", Get(actual, "preferredFloorPreferences"));
        Call(pet, "SetBehaviorTraits", Get(actual, "behaviorTraits"));
        Call(pet, "SetRequirements", Get(actual, "requirements"));
        Call(pet, "SetAdjacencyPreferences", Get(actual, "adjacencyPreferences"));
        yield return null;
        var resolver = GameType("TutorialTargetResolver").GetMethod("Resolve",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        RectTransform[] Resolve(string json) => ((IEnumerable)resolver.Invoke(null, new[]
        {
            board, Get(tutorial, "panel"), Get(tutorial, "lastPlaced"), null, Json("TutorialTarget", json)
        })).Cast<RectTransform>().Where(r => r != null && r.gameObject.activeInHierarchy).ToArray();

        Assert.That(Resolve("{\"kind\":1,\"trait\":11,\"part\":1}"), Is.Not.Empty);
        Assert.That(Resolve("{\"kind\":2,\"behavior\":2,\"part\":1}").Single().IsChildOf(pet.transform), Is.True);
        Assert.That(Resolve("{\"kind\":3,\"requirement\":0,\"part\":1}"), Is.Not.Empty);
        Assert.That(Resolve("{\"kind\":3,\"requirement\":1,\"part\":1}"), Is.Not.Empty);
        Assert.That(Resolve("{\"kind\":4,\"adjacency\":2,\"part\":1}"), Is.Not.Empty);
        Assert.That(Resolve("{\"kind\":5,\"floor\":0,\"part\":1}"), Is.Not.Empty);
        Assert.That(Resolve("{\"kind\":8,\"trait\":9,\"part\":1}"), Is.Not.Empty);
        Assert.That(Resolve("{\"kind\":8,\"trait\":5,\"part\":1}"), Is.Not.Empty);
        Assert.That(Resolve("{\"kind\":10}").Length, Is.EqualTo(3));
        var stairs = Resolve("{\"kind\":11}");
        Assert.That(stairs.Length, Is.EqualTo(6));
        UnityEngine.Object.Destroy(stairs[0].gameObject);
        yield return null;
        Assert.That(Resolve("{\"kind\":11}").Length, Is.EqualTo(5));

        var room = TutorialRooms(board).First(r => IsGuestRoom(r) &&
            (int)r.GetType().GetProperty("FloorIndex").GetValue(r) == 2 &&
            (int)r.GetType().GetProperty("ColumnIndex").GetValue(r) == 1);
        Call(board, "OnGuestCardDropped", pet, room, false, -1);
        yield return WaitFor(() => TutorialStep(tutorial) == 1, "Pet placed and emote present");
        Assert.That(Resolve("{\"kind\":6,\"part\":3}"), Is.Not.Empty);
        var actualNoise = TutorialRooms(board).Where(r => IsGuestRoom(r) && (bool)Call(room, "IsNoiseAdjacentTo", r))
            .Select(r => r.transform).ToArray();
        Assert.That(Resolve("{\"kind\":15,\"neighbors\":3,\"behavior\":2,\"adjacency\":1,\"useBehaviorSource\":true}"),
            Is.EquivalentTo(actualNoise));
        Call(progress, "EndPlaytest");
        yield return SceneManager.LoadSceneAsync("MainMenu");
    }



}
#endif

