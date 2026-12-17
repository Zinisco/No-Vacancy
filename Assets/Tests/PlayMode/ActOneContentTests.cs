#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public partial class PuzzleGenerationTests
{
    [Test]
    public void ActOneProductionScheduleAndContentAreRegistered()
    {
        var catalog = LoadChapterCatalog();
        DialogueCall(catalog, "ValidateDialogue");
        var ids = new HashSet<string>();
        var chapters = (IList)Get(catalog, "chapters");
        string[] titles = { "Coming Home", "A Fresh Start", "Signs of Life", "Just Like Old Times" };
        int[] counts = { 20, 14, 13, 17 };
        var schedule = new List<string>();
        for (int i = 0; i < 4; i++)
        {
            var chapter = chapters[i];
            Assert.That(Get(chapter, "chapterName"), Is.EqualTo(titles[i]));
            string intro = (string)Get(chapter, "chapterIntroductionId");
            Assert.That(intro, Is.EqualTo($"ch0{i + 1}_intro"));
            Assert.That(ids.Add(intro));
            var story = (Object)Get(chapter, "chapterIntroduction");
            Assert.That(AssetDatabase.GetAssetPath(story), Does.StartWith("Assets/Dialogue/"));
            var lines = (IList)Get(story, "lines");
            Assert.That(lines.Count, Is.EqualTo(counts[i]));
            foreach (var line in lines)
            {
                Assert.That((string)Get(line, "text"), Is.Not.Empty);
                Assert.That(Get(line, "speaker"), Is.EqualTo("Dad"));
            }

            foreach (object entry in (IList)Get(chapter, "interactiveTutorials"))
            {
                var sequence = (Object)Get(entry, "sequence");
                Assert.That(AssetDatabase.GetAssetPath(sequence), Does.StartWith("Assets/Dialogue/"));
                string id = (string)Get(sequence, "id");
                Assert.That(ids.Add(id), id);
                Assert.That(Get(entry, "previewOnly"), Is.EqualTo(id != "ch01_room_assignment" && id != "ch01_cleanliness"), id);
                Assert.That(Get(sequence, "speaker"), Is.EqualTo("Dad"));
                Assert.That(Get(entry, "startOnAdditionalArrival"), Is.EqualTo(id == "reception_additional_arrivals"));
                Assert.That(Get(entry, "trigger").ToString(), Is.EqualTo("Level"));
                var steps = ((IList)Get(sequence, "steps")).Cast<object>().ToArray();
                schedule.Add($"{i + 1}-{Get(entry, "level")} {id} {Get(entry, "condition")} {steps.Length}");
                Assert.That(steps.Select(s => Get(s, "completion").ToString()), Is.EqualTo(id == "ch01_room_assignment"
                    ? new[] { "Next", "GuestPlaced", "Next", "Next", "AllGuestsAssigned", "Submitted" }
                    : Enumerable.Repeat("Next", steps.Length)));
            }
        }
        Assert.That(schedule, Is.EqualTo(new[]
        {
            "1-1 ch01_room_assignment Always 6",
            "1-3 ch01_cleanliness CleanlinessRequirement 1",
            "1-1 reception_additional_arrivals Always 3",
            "2-1 ch02_floor_preferences FloorPreference 2",
            "2-1 ch02_elevator_preferences ElevatorGuest 3",
            "2-3 ch02_staircase_preferences NearStairs 3",
            "3-1 ch03_party_noise PartyNoise 4",
            "3-3 ch03_smoking Smoking 3",
            "3-5 ch03_pets PetAllergy 4",
            "4-1 ch04_combined_mechanics Always 3",
            "4-1 ch04_named_neighbors NamedNeighbor 2",
        }));
    }

    [UnityTest]
    public IEnumerator ProductionOpeningResumesOnlyUnfinishedContent()
    {
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        var progress = ActiveProgress();
        string prefix = "NoVacancy.ActOne." + System.Guid.NewGuid().ToString("N") + ".";
        Set(progress, "campaignSavePrefix", prefix);
        try
        {
            DialogueCall(progress, "MarkDialogueCompleted", "ch01_room_assignment");
            Call(progress, "StartNewGame");
            yield return WaitFor(() => IsPlaying(ActiveDialogue()), "Production title");
            Assert.That(QueuedDialogue(progress), Is.EqualTo(new[] { "campaign.opening-title-card", "ch01_intro" }));
            Call(ActiveDialogue(), "Skip");
            yield return WaitFor(() => Get(ActiveDialogue(), "currentSequence") != null, "Production intro");
            Assert.That(HandCards(ActiveBoard()), Is.Empty);
            var music = GameObject.Find("MusicManager").GetComponent<AudioSource>();
            Assert.That(music.playOnAwake || music.isPlaying, Is.False);
            Call(ActiveDialogue(), "Skip");
            yield return WaitFor(() => TutorialActive(ActiveTutorial()), "Production opening");
            Assert.That(Get(ActiveBoard(), "nextCardId"), Is.EqualTo(2));
            Assert.That(Get(Get(Get(ActiveTutorial(), "current"), "sequence"), "id"), Is.EqualTo("ch01_room_assignment"));
            yield return SceneManager.LoadSceneAsync("MainMenu");
            Call(progress, "ContinueGame");
            yield return WaitFor(() => TutorialActive(ActiveTutorial()), "Interrupted opening resumes");
            Assert.That(QueuedDialogue(progress), Is.Empty);
            yield return null;
            DialogueCall(ActiveTutorial(), "Skip");
            var pause = (Component)Object.FindFirstObjectByType(GameType("PauseMenuController"));
            Call(pause, "TogglePauseGame");
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(PlayerPrefs.GetString(prefix + "TutorialCompletion"), Does.Contain("ch01_room_assignment"));
            var board = ActiveBoard();
            Call(progress, "RetryCurrentLevel");
            yield return WaitFor(() => board == null && ActiveBoard() != null && HandCards(ActiveBoard()).Length == 2 &&
                BoardIdle(ActiveBoard()), "Retry ready");
            Assert.That(ActiveTutorial(), Is.Null);
            yield return SceneManager.LoadSceneAsync("MainMenu");
            Call(progress, "ContinueGame");
            yield return WaitFor(() => ActiveBoard() != null && HandCards(ActiveBoard()).Length == 2 &&
                BoardIdle(ActiveBoard()), "Continue ready");
            Assert.That(TutorialActive(ActiveTutorial()), Is.False);
        }
        finally
        {
            foreach (var key in new[] { "CurrentStoryLevel", "CurrentPuzzleSeed", "TutorialCompletion", "CampaignRecords", "HighestUnlockedLevel", "LevelStars_5" })
                PlayerPrefs.DeleteKey(prefix + key);
            PlayerPrefs.Save();
            RemoveProgress();
        }
    }

    [UnityTest]
    public IEnumerator DisabledLessonsStaySilentDuringRefillAndResume()
    {
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        var progress = ActiveProgress();
        Set(progress, "isPlaytest", true);
        DialogueCall(progress, "LoadGeneratedLevel", 3, 0, 107, false, false);
        yield return WaitFor(() => ActiveBoard() != null && HandCards(ActiveBoard()).Length == 6 &&
            BoardIdle(ActiveBoard()), "Chapter four hand");
        Assert.That(ActiveTutorial(), Is.Null);
        var board = ActiveBoard();
        var pause = (Component)Object.FindFirstObjectByType(GameType("PauseMenuController"));
        for (int i = 0; i < 6; i++)
        {
            Call(pause, "TogglePauseGame");
            Assert.That(Cursor.visible);
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
            Assert.That(Time.timeScale, Is.EqualTo(i % 2 == 0 ? 0f : 1f));
            yield return null;
        }
        var card = HandCards(board)[0];
        var room = TutorialRooms(board).First(IsGuestRoom);
        Call(board, "OnGuestCardDropped", card, room, false, -1);
        yield return WaitFor(() => BoardIdle(board) && HandCards(board).Length == 6, "Automatic refill");
        Assert.That(Occupant(room), Is.SameAs(card));
        Assert.That(ActiveTutorial(), Is.Null);
        Call(progress, "EndPlaytest");
        yield return SceneManager.LoadSceneAsync("MainMenu");
    }

    [UnityTest]
    public IEnumerator ClosedRoomsRejectPlacementAndKeepTheirLock()
    {
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        var progress = ActiveProgress();
        Set(progress, "isPlaytest", true);
        DialogueCall(progress, "LoadGeneratedLevel", 0, 1, 101, false, false);
        yield return WaitFor(() => ActiveBoard() != null && HandCards(ActiveBoard()).Length > 0 &&
            BoardIdle(ActiveBoard()), "Opening floor");
        var board = ActiveBoard();
        var room = TutorialRooms(board).First(r => (bool)r.GetType().GetProperty("IsClosed").GetValue(r));
        Assert.That(room.transform.Find("ClosedVisual/Lock").gameObject.activeInHierarchy);
        Assert.That(room.transform.Find("GuestPlacementArea").gameObject.activeInHierarchy, Is.False);
        Assert.That(((Transform)Get(room, "traitIconContainer")).gameObject.activeInHierarchy, Is.False);
        var card = HandCards(board)[0];
        Call(board, "OnGuestCardDropped", card, room, false, -1);
        yield return WaitFor(() => BoardIdle(board), "Rejected closed room");
        Assert.That(Occupant(room), Is.Null);
        Assert.That(HandCards(board), Does.Contain(card));
        Call(progress, "EndPlaytest");
        yield return SceneManager.LoadSceneAsync("MainMenu");
    }

    [UnityTest]
    public IEnumerator OptedInArrivalWaitsForARealRefillAcrossChapters()
    {
        yield return SceneManager.LoadSceneAsync("MainMenu");
        var progress = ActiveProgress();
        Set(progress, "isPlaytest", true);
        // Explicitly opt the arrival fixture back in on private clones.
        var catalog = Track(Object.Instantiate(LoadChapterCatalog()));
        var chapters = (IList)Get(catalog, "chapters");
        chapters[0] = Track(Object.Instantiate((ScriptableObject)chapters[0]));
        foreach (object entry in (IList)Get(chapters[0], "interactiveTutorials"))
            if ((string)Get(Get(entry, "sequence"), "id") == "reception_additional_arrivals")
                Set(entry, "previewOnly", false);
        Set(progress, "chapterCatalog", catalog);
        foreach (object chapter in chapters)
            foreach (object entry in (IList)Get(chapter, "interactiveTutorials"))
            {
                var id = (string)Get(Get(entry, "sequence"), "id");
                if (id != "reception_additional_arrivals")
                    DialogueCall(progress, "MarkDialogueCompleted", id);
            }
        DialogueCall(progress, "LoadGeneratedLevel", 3, 5, 1097, false, false);
        yield return WaitFor(() => ActiveTutorial() != null && BoardIdle(ActiveBoard()), "Production hand");
        var tutorial = ActiveTutorial();
        var board = ActiveBoard();
        Assert.That(TutorialActive(tutorial), Is.False);
        Assert.That((int)Get(tutorial, "arrivalCount"), Is.Zero);
        Call(board, "OnGuestCardDropped", HandCards(board)[0], TutorialRooms(board).First(IsGuestRoom), false, -1);
        yield return WaitFor(() => TutorialActive(tutorial), "First automatic refill");
        Assert.That(Get(Get(Get(tutorial, "current"), "sequence"), "id"), Is.EqualTo("reception_additional_arrivals"));
        Assert.That(Get(tutorial, "arrivalCount"), Is.EqualTo(1));
        yield return null;
        DialogueCall(tutorial, "Skip");
        Assert.That(((IEnumerable)DialogueCall(progress, "GetInteractiveTutorials", (object)null)).Cast<object>(), Is.Empty);
        Call(progress, "EndPlaytest");
        yield return SceneManager.LoadSceneAsync("MainMenu");
    }
}
#endif
