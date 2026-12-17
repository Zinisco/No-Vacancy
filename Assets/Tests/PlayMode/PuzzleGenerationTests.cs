#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

public partial class PuzzleGenerationTests
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly List<UnityEngine.Object> fixtures = new();

    // The game still uses Unity's predefined Assembly-CSharp. A test asmdef cannot reference it directly.
    private static Type GameType(string name) => Type.GetType(name + ", Assembly-CSharp", throwOnError: true);
    private static FieldInfo Field(object target, string name) =>
        target.GetType().GetField(name, BindingFlags.Public | PrivateInstance);
    private static void Set(object target, string name, object value) => Field(target, name).SetValue(target, value);
    private static object Get(object target, string name) => Field(target, name).GetValue(target);
    private static object Json(string type, string json) => JsonUtility.FromJson(json, GameType(type));
    private static IList ListOf(string type) =>
        (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(GameType(type)));

    private T Track<T>(T fixture) where T : UnityEngine.Object
    {
        fixtures.Add(fixture);
        return fixture;
    }

    private ScriptableObject NewAsset(string type) => Track(ScriptableObject.CreateInstance(GameType(type)));

    private ScriptableObject NewGeneratorSettings()
    {
        ScriptableObject settings = NewAsset("LevelGeneratorSettings");
        Set(settings, "ruleset", Json("LevelRuleset", "{\"allowedTraits\":[0]}"));
        return settings;
    }

    private Component NewManager()
    {
        var host = Track(new GameObject("Progression test fixture"));
        host.SetActive(false);
        return host.AddComponent(GameType("LevelProgressManager"));
    }

    [TearDown]
    public void DestroyFixtures()
    {
        for (int i = fixtures.Count - 1; i >= 0; i--)
        {
            if (fixtures[i] != null)
                UnityEngine.Object.DestroyImmediate(fixtures[i]);
        }
        fixtures.Clear();
    }

    [Test]
    public void InvalidSettingsFailBeforeAnAttempt()
    {
        ScriptableObject settings = NewGeneratorSettings();

        Set(settings, "guestCount", 0);
        AssertInvalid(settings, "must be positive");

        Set(settings, "guestCount", 2);
        Set(settings, "floorCount", 1);
        Set(settings, "roomsPerFloor", 2);
        ((IList)Get(settings, "closedRoomRules")).Add(Json("ClosedRoomRule", "{\"floorIndex\":1,\"closedRoomCount\":1}"));
        AssertInvalid(settings, "only 1 are available");

        ((IList)Get(settings, "closedRoomRules")).Clear();
        var interactions = (IList)Get(settings, "requiredGuestInteractions");
        interactions.Add(Enum.ToObject(GameType("GuestInteractionType"), 1));
        AssertInvalid(settings, "neighboring open rooms");

        Set(settings, "roomsPerFloor", 3);
        interactions.Add(Enum.ToObject(GameType("GuestInteractionType"), 2));
        AssertInvalid(settings, "distinct guests");
    }

    [Test]
    public void EditorAssetGenerationUsesTheSameInvalidConfigurationCheck()
    {
        ScriptableObject settings = NewGeneratorSettings();
        Set(settings, "guestCount", 0);
        Type editorGenerator = Type.GetType("LevelConfigGenerator, Assembly-CSharp-Editor", throwOnError: true);
        LogAssert.Expect(LogType.Error, new Regex("Invalid generator configuration:.*must be positive"));
        Assert.That(editorGenerator.GetMethod("CreateLevelAsset").Invoke(null, new object[] { settings, 300 }), Is.Null);
    }

    [Test]
    public void AnEmptyGuestListIsNeverASolution()
    {
        IList rooms = ListOf("GeneratedRoomData");
        rooms.Add(Json("GeneratedRoomData", "{\"floorIndex\":1,\"columnIndex\":0}"));
        Assert.That(HasSolution(rooms, ListOf("GeneratedGuestData")), Is.False);
    }

    [TestCase(9, 1)]
    [TestCase(5, 0)]
    public void GeneratedRequirementsAreCompatibleWithTheSourceRoom(int roomTrait, int expectedRequirement)
    {
        var settings = NewGeneratorSettings();
        Set(settings, "guestCount", 1);
        Set(settings, "minPreferencesPerGuest", 1);
        Set(settings, "maxPreferencesPerGuest", 1);
        Set(settings, "ruleset", Json("LevelRuleset",
            "{\"allowedTraits\":[0],\"allowRequirements\":true,\"allowedRequirements\":[0,1]}"));

        IList rooms = ListOf("GeneratedRoomData");
        rooms.Add(Json("GeneratedRoomData", $"{{\"floorIndex\":1,\"columnIndex\":0,\"traits\":[0,{roomTrait}]}}"));
        MethodInfo generateGuests = GameType("LevelGenerator").GetMethod("GenerateGuests");
        var randomState = UnityEngine.Random.state;
        int assigned = 0;
        try
        {
            for (int seed = 0; seed < 50; seed++)
            {
                UnityEngine.Random.InitState(seed);
                IList guests = (IList)generateGuests.Invoke(null, new object[] { settings, rooms });
                Assert.That(guests.Count, Is.EqualTo(1));
                Assert.That(((IList)Get(guests[0], "preferredTraits")).Count, Is.EqualTo(1));
                Assert.That(HasSolution(rooms, guests), Is.True);
                var requirements = (IList)Get(guests[0], "requirements");
                if (requirements.Count == 0)
                    continue;
                Assert.That(Convert.ToInt32(requirements[0]), Is.EqualTo(expectedRequirement));
                assigned++;
            }
        }
        finally
        {
            UnityEngine.Random.state = randomState;
        }
        Assert.That(assigned, Is.GreaterThan(0), "The compatible requirement should still be generated.");
    }

    private static void AssertInvalid(ScriptableObject settings, string errorFragment)
    {
        object[] arguments = { settings, 101, 300, null, 0, null };
        Assert.That(Generate(arguments), Is.False);
        Assert.That(arguments[3], Is.Null);
        Assert.That(arguments[4], Is.EqualTo(0));
        Assert.That((string)arguments[5], Does.Contain(errorFragment));
    }

    private static bool Generate(object[] arguments) =>
        (bool)GameType("RuntimeLevelGenerator").GetMethod("TryGenerate").Invoke(null, arguments);

    [Test]
    public void AuthoredMilestonesAreDeterministicAndAcceptedPuzzlesAreSolvable()
    {
        var catalog = LoadChapterCatalog();
        var chapters = (IList)Get(catalog, "chapters");
        Component manager = NewManager();
        Set(manager, "chapterCatalog", catalog);
        MethodInfo resolve = manager.GetType().GetMethod("CreateSettingsForCurrentLevel", PrivateInstance);
        int accepted = 0;
        for (int chapter = 0; chapter < chapters.Count; chapter++)
        {
            foreach (int level in new[] { 0, 2, 4 })
            {
                var settings = Track((ScriptableObject)resolve.Invoke(manager, new object[] { chapters[chapter], chapter, level }));
                foreach (int seed in new[] { 101, 202 })
                {
                    object[] first = { settings, seed, 300, null, 0, null };
                    object[] second = { settings, seed, 300, null, 0, null };
                    bool success = Generate(first);
                    Assert.That(Generate(second), Is.EqualTo(success));
                    Assert.That(second[4], Is.EqualTo(first[4]));
                    if (!success)
                    {
                        Assert.That(second[5], Is.EqualTo(first[5]));
                        continue;
                    }

                    var puzzle = Track((ScriptableObject)first[3]);
                    var repeated = Track((ScriptableObject)second[3]);
                    Assert.That(JsonUtility.ToJson(repeated), Is.EqualTo(JsonUtility.ToJson(puzzle)));
                    var guests = CopyEntries(puzzle, "guests", "GeneratedGuestData");
                    var rooms = CopyEntries(puzzle, "rooms", "GeneratedRoomData");
                    Assert.That(guests.Count, Is.EqualTo(Get(settings, "guestCount")));
                    foreach (object guest in guests)
                    {
                        int count = ((IList)Get(guest, "preferredTraits")).Count;
                        Assert.That(count, Is.InRange(
                            (int)Get(settings, "minPreferencesPerGuest"), (int)Get(settings, "maxPreferencesPerGuest")));
                    }
                    Assert.That(HasSolution(rooms, guests), Is.True);
                    Assert.That(HasMeaningfulInteractions(rooms, guests, (IList)Get(settings, "requiredGuestInteractions")), Is.True);
                    accepted++;
                }
            }
        }

        Assert.That(accepted, Is.GreaterThanOrEqualTo(18), "Every sampled milestone in Chapters 1–3 generated before the optimization.");
    }

    private static IList CopyEntries(ScriptableObject puzzle, string field, string type)
    {
        IList list = ListOf(type);
        foreach (object entry in (IList)Get(puzzle, field))
            list.Add(Json(type, JsonUtility.ToJson(entry)));
        return list;
    }

    [TestCase(1, true)]
    [TestCase(2, false)]
    public void NamedNeighborMustBeImmediatelyAdjacent(int column, bool expected)
    {
        IList rooms = ListOf("GeneratedRoomData");
        rooms.Add(Json("GeneratedRoomData", "{\"floorIndex\":1,\"columnIndex\":0}"));
        rooms.Add(Json("GeneratedRoomData", $"{{\"floorIndex\":1,\"columnIndex\":{column}}}"));
        IList guests = ListOf("GeneratedGuestData");
        guests.Add(Json("GeneratedGuestData", "{\"guestName\":\"Alex\",\"adjacencyPreferences\":[{\"type\":2,\"targetGuestName\":\"Casey\"}]}"));
        guests.Add(Json("GeneratedGuestData", "{\"guestName\":\"Casey\"}"));
        Assert.That(HasSolution(rooms, guests), Is.EqualTo(expected));
    }

    [Test]
    public void MeaningfulInteractionHeuristicCanAcceptAnUnreachableConflict()
    {
        IList rooms = ListOf("GeneratedRoomData");
        rooms.Add(Json("GeneratedRoomData", "{\"floorIndex\":1,\"columnIndex\":0,\"traits\":[0]}"));
        rooms.Add(Json("GeneratedRoomData", "{\"floorIndex\":1,\"columnIndex\":1,\"traits\":[2,4]}"));
        rooms.Add(Json("GeneratedRoomData", "{\"floorIndex\":1,\"columnIndex\":3,\"traits\":[4]}"));
        IList guests = ListOf("GeneratedGuestData");
        guests.Add(Json("GeneratedGuestData", "{\"preferredTraits\":[0],\"behaviorTraits\":[1]}"));
        guests.Add(Json("GeneratedGuestData", "{\"preferredTraits\":[4],\"adjacencyPreferences\":[{\"type\":0}]}"));
        guests.Add(Json("GeneratedGuestData", "{\"preferredTraits\":[2]}"));
        IList interactions = ListOf("GuestInteractionType");
        interactions.Add(Enum.ToObject(GameType("GuestInteractionType"), 1));
        Assert.That(HasMeaningfulInteractions(rooms, guests, interactions), Is.True);
        // With the smoking rule removed, the third guest still forces the sensitive guest into column 3.
        ((IList)Get(guests[1], "adjacencyPreferences")).Clear();
        Assert.That(GameType("LevelValidator").GetMethod("HasUniqueSolution").Invoke(null, new object[] { rooms, guests }), Is.True);
    }

    [UnityTest]
    public IEnumerator FailedAdvancePreservesCampaignStateAndPuzzle()
    {
        var settings = NewGeneratorSettings();
        var chapter = NewAsset("ChapterConfig");
        Set(chapter, "campaignId", "failure");
        Set(chapter, "chapterName", "Failure fixture");
        Set(chapter, "baseGeneratorSettings", settings);
        Set(chapter, "levelCount", 2);
        ((IList)Get(chapter, "difficultySteps")).Add(Json("LevelDifficultyStep", "{\"startingLevel\":2,\"guestCount\":99}"));

        Component manager = NewManager();
        var catalog = NewAsset("ChapterCatalog");
        ((IList)Get(catalog, "chapters")).Add(chapter);
        Set(manager, "chapterCatalog", catalog);
        string prefix = "NoVacancy.Tests." + Guid.NewGuid().ToString("N") + ".";
        Set(manager, "campaignSavePrefix", prefix);
        Set(manager, "currentPuzzleSeed", 654);
        var previousLevel = NewAsset("LevelConfig");
        var current = manager.GetType().GetProperty("CurrentLevelConfig");
        current.SetValue(manager, previousLevel);
        string[] keys = { "CurrentStoryLevel", "CurrentPuzzleSeed", "HighestUnlockedLevel", "LevelStars_0", "LevelStars_1" };
        int[] before = Array.ConvertAll(keys, key => PlayerPrefs.GetInt(key, int.MinValue));
        string[] temporaryKeys = Array.ConvertAll(keys, key => prefix + key);
        int[] temporaryValues = { 0, 654, 1, 5, 0 };
        try
        {
            for (int i = 0; i < temporaryKeys.Length; i++)
                PlayerPrefs.SetInt(temporaryKeys[i], temporaryValues[i]);

            LogAssert.Expect(LogType.Error, new Regex("Could not generate chapter 'Failure fixture' level 2.*99 guests"));
            manager.GetType().GetMethod("ContinueToNextLevel").Invoke(manager, null);
            Assert.That(current.GetValue(manager), Is.SameAs(previousLevel));
            Assert.That(Get(manager, "currentChapterIndex"), Is.EqualTo(0));
            Assert.That(Get(manager, "currentLevelIndex"), Is.EqualTo(0));
            Assert.That(Get(manager, "currentPuzzleSeed"), Is.EqualTo(654));
            Assert.That(Array.ConvertAll(temporaryKeys, key => PlayerPrefs.GetInt(key, int.MinValue)), Is.EqualTo(temporaryValues));
            Assert.That(Array.ConvertAll(keys, key => PlayerPrefs.GetInt(key, int.MinValue)), Is.EqualTo(before));
        }
        finally
        {
            foreach (string key in temporaryKeys)
                PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
        yield return null;
    }

    [TestCase(0, 1, 1, 1, false)] // smoking, horizontal
    [TestCase(0, 1, 2, 0, true)] // smoking, vertical
    [TestCase(1, 0, 1, 1, false)] // party, horizontal
    [TestCase(1, 0, 2, 0, false)] // party, vertical
    [TestCase(1, 0, 2, 1, true)] // party, diagonal
    [TestCase(1, 2, 2, 0, false)] // pet noise, vertical
    [TestCase(1, 2, 2, 1, true)] // pet noise, diagonal
    [TestCase(3, 2, 1, 1, false)] // pet allergy, horizontal
    [TestCase(3, 2, 2, 0, true)] // pet allergy, vertical
    [TestCase(3, 2, 2, 1, true)] // pet allergy, diagonal
    [TestCase(2, 0, 1, 1, true)] // named neighbor, horizontal
    [TestCase(2, 0, 2, 0, false)] // named neighbor, vertical
    public void GameplayAndSolverAgreeOnNeighborRules(int preference, int behavior, int floor, int column, bool expected)
    {
        Component board = NewBoard();
        string roomA = "{\"floorIndex\":1,\"columnIndex\":0,\"traits\":[0]}";
        string roomB = $"{{\"floorIndex\":{floor},\"columnIndex\":{column},\"traits\":[1]}}";
        Component a = AddRoom(board, roomA);
        Component b = AddRoom(board, roomB);
        string prefs = $"{{\"preferredTraits\":[0],\"adjacencyPreferences\":[{{\"type\":{preference},\"targetGuestName\":\"Casey\"}}]}}";
        string neighbor = $"{{\"guestName\":\"Casey\",\"preferredTraits\":[1],\"behaviorTraits\":[{behavior}]}}";
        Component card = AddCard(board, a, "Alex", prefs);
        AddCard(board, b, "Casey", neighbor);
        IList rooms = ListOf("GeneratedRoomData");
        rooms.Add(Json("GeneratedRoomData", roomA));
        rooms.Add(Json("GeneratedRoomData", roomB));
        IList guests = ListOf("GeneratedGuestData");
        guests.Add(Json("GeneratedGuestData", prefs));
        guests.Add(Json("GeneratedGuestData", neighbor));
        Assert.That(card.GetType().GetMethod("IsPerfectMatch").Invoke(card, new object[] { a }), Is.EqualTo(expected));
        Assert.That(HasSolution(rooms, guests), Is.EqualTo(expected));
    }

    [TestCase(4, 2, 2, false)]
    [TestCase(4, 2, 0, false)]
    [TestCase(3, 2, 0, true)]
    [TestCase(1, 0, 9, false)]
    [TestCase(2, 1, 5, false)]
    [TestCase(1, 1, 0, false)]
    public void GameplayAndSolverAgreeOnFloorAndRoomRequirements(int floor, int preference, int trait, bool expected)
    {
        Component board = NewBoard();
        string traits = trait == 5 || trait == 9 ? $"0,{trait}" : trait.ToString();
        string roomData = $"{{\"floorIndex\":{floor},\"columnIndex\":0,\"traits\":[{traits}]}}";
        string guestData = $"{{\"preferredFloorPreferences\":[{preference}],\"requirements\":[0,1],\"preferredTraits\":[0]}}";
        Component room = AddRoom(board, roomData);
        Component card = AddCard(board, room, "Alex", guestData);
        IList rooms = ListOf("GeneratedRoomData");
        rooms.Add(Json("GeneratedRoomData", roomData));
        IList guests = ListOf("GeneratedGuestData");
        guests.Add(Json("GeneratedGuestData", guestData));
        Assert.That(card.GetType().GetMethod("IsPerfectMatch").Invoke(card, new object[] { room }), Is.EqualTo(expected));
        Assert.That(HasSolution(rooms, guests), Is.EqualTo(expected));
    }

    private static ScriptableObject LoadChapterCatalog() =>
        (ScriptableObject)AssetDatabase.LoadAssetAtPath("Assets/Levels/ChapterCatalog.asset", GameType("ChapterCatalog"));

    [Test]
    public void CatalogHasFourPlayableChaptersAndValidEffectiveMilestones()
    {
        var chapters = (IList)Get(LoadChapterCatalog(), "chapters");
        Assert.That(chapters.Count, Is.EqualTo(4));
        string[] names = { "One", "Two", "Three", "Four" };
        for (int i = 0; i < chapters.Count; i++)
        {
            var chapter = (ScriptableObject)chapters[i];
            Assert.That(AssetDatabase.GetAssetPath(chapter), Is.EqualTo($"Assets/Levels/Chapter{names[i]}Config.asset"));
            Assert.That((int)Get(chapter, "levelCount"), Is.EqualTo(6));
            Assert.That(Get(chapter, "baseGeneratorSettings"), Is.Not.Null);
            var milestones = ((IList)Get(chapter, "difficultySteps")).Cast<object>()
                .Select(step => (int)Get(step, "startingLevel")).ToArray();
            Assert.That(milestones, Is.EqualTo(new[] { 0, 3, 5 }));
            Assert.That(milestones.Select(level => Mathf.Max(1, level)), Is.EqualTo(new[] { 1, 3, 5 }));
        }
    }

    [Test]
    public void GenerationUsesPhysicalThirdFloorInAFourFloorHotel()
    {
        var settings = NewGeneratorSettings();
        Set(settings, "guestCount", 4);
        Set(settings, "minPreferencesPerGuest", 1);
        Set(settings, "maxPreferencesPerGuest", 1);
        Set(settings, "ruleset", Json("LevelRuleset", "{\"allowFloorPreferences\":true,\"allowedTraits\":[0,1,2,3]}"));
        IList rooms = ListOf("GeneratedRoomData");
        for (int i = 0; i < 4; i++)
            rooms.Add(Json("GeneratedRoomData", $"{{\"floorIndex\":{i + 1},\"columnIndex\":0,\"traits\":[{i}]}}"));

        var random = UnityEngine.Random.state;
        int requestsForThird = 0;
        try
        {
            for (int seed = 0; seed < 24; seed++)
            {
                UnityEngine.Random.InitState(seed);
                var guests = (IList)GameType("LevelGenerator").GetMethod("GenerateGuests").Invoke(null, new object[] { settings, rooms });
                Assert.That(guests.Count, Is.EqualTo(4));
                Assert.That(HasSolution(rooms, guests), Is.True);
                foreach (object guest in guests)
                {
                    var floors = (IList)Get(guest, "preferredFloorPreferences");
                    if (floors.Count == 0 || Convert.ToInt32(floors[0]) != 2)
                        continue;

                    Assert.That(Convert.ToInt32(((IList)Get(guest, "preferredTraits"))[0]), Is.EqualTo(2),
                        "ThirdFloor should only be generated from the room on floor 3.");
                    requestsForThird++;
                }
            }
        }
        finally
        {
            UnityEngine.Random.state = random;
        }
        Assert.That(requestsForThird, Is.GreaterThan(0));
    }

    private Component NewBoard()
    {
        var host = Track(new GameObject("Board fixture"));
        host.SetActive(false);
        return host.AddComponent(GameType("GameManager"));
    }

    private Component AddRoom(Component board, string json)
    {
        GameObject host = Track(new GameObject("Room fixture", typeof(RectTransform)));
        Component room = host.AddComponent(GameType("RoomSlot"));
        room.GetType().GetMethod("Initialize").Invoke(room, new[] { board, Json("LevelRoomEntry", json) });
        ((IList)Get(board, "roomSlots")).Add(room);
        return room;
    }

    private Component AddCard(Component board, Component room, string name, string json)
    {
        GameObject host = Track(new GameObject("Card fixture", typeof(RectTransform)));
        Component card = host.AddComponent(GameType("GuestCard"));
        card.GetType().GetMethod("Initialize").Invoke(card, new object[] { name, name, board });
        object guest = Json("GeneratedGuestData", json);
        foreach (string field in new[] { "preferredTraits", "preferredFloorPreferences", "requirements", "behaviorTraits", "adjacencyPreferences" })
            Set(card, field, Get(guest, field));
        room.GetType().GetMethod("SetCard").Invoke(room, new object[] { card });
        return card;
    }

    private static void PrepareHandTest(Component progress)
    {
        Assert.That(Get(progress, "isPlaytest"), Is.True);
        // Exercise unrestricted hand input in an isolated playtest after all lessons.
        foreach (object chapter in (IList)Get(LoadChapterCatalog(), "chapters"))
            foreach (object entry in (IList)Get(chapter, "interactiveTutorials"))
                DialogueCall(progress, "MarkDialogueCompleted", Get(Get(entry, "sequence"), "id"));
    }

    [UnityTest]
    public IEnumerator CardOperationsPreserveStateAndCampaignProgress()
    {
        var savedRandom = UnityEngine.Random.state;
        UnityEngine.Random.InitState(101);
        string[] saveKeys = new[] { "CurrentStoryLevel", "CurrentPuzzleSeed", "HighestUnlockedLevel" }
            .Concat(Enumerable.Range(0, 24).Select(i => "LevelStars_" + i)).ToArray();
        int[] Campaign() => saveKeys.Select(key => PlayerPrefs.GetInt(key, int.MinValue)).ToArray();
        int[] campaignBefore = Campaign();

        yield return SceneManager.LoadSceneAsync("GameScene");
        yield return WaitFor(() => ActiveProgress() != null && (bool)Get(ActiveProgress(), "isPlaytest"),
            "Direct playtest before tutorials");
        PrepareHandTest(ActiveProgress());
        Component board = null;
        yield return WaitFor(() =>
        {
            board = (Component)UnityEngine.Object.FindFirstObjectByType(GameType("GameManager"));
            return board != null && HandCards(board).Length > 0 && !(bool)Get(board, "isBusy");
        }, "GameScene initial draw");

        Component progress = ActiveProgress();
        var sharedCatalog = LoadChapterCatalog();
        Assert.That(Get(progress, "chapterCatalog"), Is.SameAs(sharedCatalog));
        Assert.That(Get(progress, "currentChapterIndex"), Is.EqualTo(3));
        var chapter = ((IList)Get(sharedCatalog, "chapters"))[3];
        var resolved = Track((ScriptableObject)progress.GetType().GetMethod("CreateSettingsForCurrentLevel", PrivateInstance)
            .Invoke(progress, new object[] { chapter, 3, 0 }));
        var behaviorPool = ((IList)Get(Get(resolved, "ruleset"), "allowedBehaviors")).Cast<object>()
            .Select(Convert.ToInt32).ToArray();
        Assert.That(behaviorPool, Is.EquivalentTo(new[] { 0, 1, 2 }));
        object puzzle = progress.GetType().GetProperty("CurrentLevelConfig").GetValue(progress);
        int guestCount = ((IList)Get(puzzle, "guests")).Count;
        int seed = (int)Get(progress, "currentPuzzleSeed");
        object hand = Get(board, "handManager");
        int threshold = (int)hand.GetType().GetProperty("RefillThreshold").GetValue(hand);
        Assert.That(guestCount, Is.GreaterThan(threshold));

        Component[] rooms = ((IList)Get(board, "roomSlots")).Cast<Component>().ToArray();
        bool Accepts(Component room) => (bool)room.GetType().GetProperty("CanAcceptGuest").GetValue(room);
        Component Occupant(Component room) => (Component)room.GetType().GetProperty("CurrentCard").GetValue(room);
        bool Busy() => (bool)Get(board, "isBusy");
        Component OpenRoom() => rooms.First(room => Accepts(room) && Occupant(room) == null);
        Component first = HandCards(board)[0];
        Component firstRoom = OpenRoom();

        // A cancelled drag restores all of the card's input and hierarchy state.
        Transform originalParent = first.transform.parent;
        Vector3 originalPosition = first.transform.localPosition;
        bool originalRaycasts = first.GetComponent<CanvasGroup>().blocksRaycasts;
        var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        Call(first, "OnBeginDrag", pointer);
        Assert.That(first.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
        pointer.position = new Vector2(-10000, -10000);
        Call(first, "OnDrag", pointer);
        Call(first, "OnCancel", new BaseEventData(EventSystem.current));
        Assert.That(first.transform.parent, Is.SameAs(originalParent));
        Assert.That(first.transform.localPosition, Is.EqualTo(originalPosition));
        Assert.That(first.GetComponent<CanvasGroup>().blocksRaycasts, Is.EqualTo(originalRaycasts));

        // An elevator is a rejected drop target and the existing return animation still completes.
        Call(first, "OnBeginDrag", pointer);
        Call(first, "OnDrag", pointer);
        pointer.pointerCurrentRaycast = new RaycastResult { gameObject = rooms.First(room => !Accepts(room)).gameObject };
        Call(first, "OnEndDrag", pointer);
        yield return WaitFor(() => !Busy(), "Rejected drop return");
        Assert.That(first.transform.parent, Is.SameAs(originalParent));
        Assert.That(first.GetComponent<CanvasGroup>().blocksRaycasts, Is.EqualTo(originalRaycasts));
        Assert.That(HandCards(board), Does.Contain(first));

        Call(board, "OnGuestCardLeftClicked", first);
        Call(board, "OnRoomLeftClicked", firstRoom);
        Component second = HandCards(board)[0];
        Assert.That(Busy(), Is.True);
        Call(second, "OnBeginDrag", pointer);
        Assert.That(Get(board, "draggingCard"), Is.Null);
        Call(board, "OnGuestCardRightClicked", first);
        yield return WaitFor(() => !Busy(), "Click placement and refill");
        Assert.That(Occupant(firstRoom), Is.SameAs(first));
        Assert.That(HandCards(board).Length, Is.EqualTo(threshold));

        Component secondRoom = OpenRoom();
        Call(second, "OnBeginDrag", pointer);
        Call(second, "OnDrag", pointer);
        pointer.pointerCurrentRaycast = new RaycastResult { gameObject = secondRoom.gameObject };
        Call(second, "OnEndDrag", pointer);
        yield return WaitFor(() => !Busy(), "Drag placement and refill");
        Assert.That(Occupant(secondRoom), Is.SameAs(second));
        Assert.That(HandCards(board).Length, Is.EqualTo(threshold));

        Component swap = HandCards(board)[0];
        Call(board, "OnGuestCardDropped", swap, firstRoom, false, -1);
        yield return WaitFor(() => !Busy(), "Hand-to-room swap");
        Assert.That(Occupant(firstRoom), Is.SameAs(swap));
        Assert.That(HandCards(board), Does.Contain(first));
        Assert.That(HandCards(board).Length, Is.EqualTo(threshold));

        int QueueCount() => ((ICollection)Get(board, "guestQueue")).Count;
        int waiting = QueueCount();
        Assert.That(waiting, Is.GreaterThan(0));
        Call(board, "OnGuestCardRightClicked", second);
        yield return WaitFor(() => !Busy(), "Return a ninth card while guests are waiting");
        Assert.That(HandCards(board).Length, Is.EqualTo(threshold + 1));
        Assert.That(QueueCount(), Is.EqualTo(waiting));
        Assert.That(Occupant(secondRoom), Is.Null);

        // Dropping an assigned guest on a full hand must work through the drag path too.
        Call(swap, "OnBeginDrag", pointer);
        var area = (RectTransform)Get(UnityEngine.Object.FindFirstObjectByType(GameType("HandDropZone")), "dropArea");
        pointer.position = RectTransformUtility.WorldToScreenPoint(null, area.TransformPoint(area.rect.center));
        Call(swap, "OnDrag", pointer);
        Call(swap, "OnEndDrag", pointer);
        yield return WaitFor(() => !Busy(), "Drag assigned guest into an overflowing hand");
        Assert.That(HandCards(board).Length, Is.EqualTo(threshold + 2));
        Assert.That(QueueCount(), Is.EqualTo(waiting));
        Assert.That(Occupant(firstRoom), Is.Null);

        Call(board, "OnGuestCardDropped", swap, firstRoom, false, -1);
        yield return WaitFor(() => !Busy(), "Place from overflowing hand");
        Call(board, "OnGuestCardDropped", second, secondRoom, false, -1);
        yield return WaitFor(() => !Busy(), "Place down to the refill threshold");
        Assert.That(HandCards(board).Length, Is.EqualTo(threshold));
        Assert.That(QueueCount(), Is.EqualTo(waiting));

        Call(board, "OnGuestCardDropped", swap, secondRoom, false, -1);
        yield return WaitFor(() => !Busy(), "Swap two occupied rooms");
        Assert.That(Occupant(firstRoom), Is.SameAs(second));
        Assert.That(Occupant(secondRoom), Is.SameAs(swap));
        Call(board, "OnGuestCardDropped", swap, firstRoom, false, -1);
        yield return WaitFor(() => !Busy(), "Restore room arrangement");

        Component refillTrigger = HandCards(board)[0];
        Call(board, "OnGuestCardDropped", refillTrigger, OpenRoom(), false, -1);
        yield return WaitFor(() => !Busy(), "Refill below the threshold");
        Assert.That(HandCards(board).Length, Is.EqualTo(threshold));
        Assert.That(QueueCount(), Is.EqualTo(waiting - 1));


        while (HandCards(board).Length > 0)
        {
            Component card = HandCards(board)[0];
            Component room = OpenRoom();
            Call(board, "OnGuestCardDropped", card, room, false, -1);
            yield return WaitFor(() => !Busy(), "Placement and automatic refill");
            Assert.That(Occupant(room), Is.SameAs(card));
            Assert.That(HandCards(board).Length, Is.LessThanOrEqualTo(threshold));
        }

        Call(board, "OnGuestCardRightClicked", swap);
        Assert.That(Busy(), Is.True);
        Call(board, "OnGuestCardRightClicked", second);
        Assert.That(Occupant(secondRoom), Is.SameAs(second));
        yield return WaitFor(() => !Busy(), "Right-click return");
        Assert.That(HandCards(board), Is.EqualTo(new[] { swap }));
        Call(board, "OnGuestCardDropped", swap, firstRoom, false, -1);
        yield return WaitFor(() => !Busy(), "Replace returned card");

        string[] placed = rooms.Select(Occupant).Where(card => card != null)
            .Select(card => (string)card.GetType().GetProperty("CardId").GetValue(card)).ToArray();
        Assert.That(placed.Length, Is.EqualTo(guestCount));
        Assert.That(placed.Distinct().Count(), Is.EqualTo(guestCount));
        foreach (Component room in rooms.Where(room => Occupant(room) != null))
            Assert.That(Occupant(room).GetType().GetProperty("CurrentRoom").GetValue(Occupant(room)), Is.SameAs(room));

        var arrangement = rooms.Where(room => Occupant(room) != null)
            .Select(room => (Room: room, Card: Occupant(room))).ToArray();
        foreach (var entry in arrangement)
        {
            Call(board, "OnGuestCardRightClicked", entry.Card);
            yield return WaitFor(() => !Busy(), "Return a guest to the expanding hand");
            Assert.That(Occupant(entry.Room), Is.Null);
        }
        Assert.That(QueueCount(), Is.Zero);
        Assert.That(HandCards(board), Is.EquivalentTo(arrangement.Select(entry => entry.Card)));
        foreach (var entry in arrangement)
        {
            Call(board, "OnGuestCardDropped", entry.Card, entry.Room, false, -1);
            yield return WaitFor(() => !Busy(), "Place a guest from the expanding hand");
            Assert.That(Occupant(entry.Room), Is.SameAs(entry.Card));
        }


        Call(board, "OnSubmitButtonPressed");
        Assert.That(Get(board, "levelSubmitted"), Is.True);
        Call(board, "OnGuestCardRightClicked", swap);
        Call(board, "OnGuestCardLeftClicked", swap);
        Call(swap, "OnBeginDrag", pointer);
        Call(board, "OnGuestCardDropped", swap, secondRoom, false, -1);
        Assert.That(Occupant(firstRoom), Is.SameAs(swap));
        Assert.That(Get(board, "draggingCard"), Is.Null);
        Assert.That(Get(board, "selectedCard"), Is.Null);
        Assert.That(Campaign(), Is.EqualTo(campaignBefore));

        Call(board, "OnRetryButtonPressed");
        yield return WaitFor(() => board == null, "Retry scene reload");
        Assert.That(progress.GetType().GetProperty("CurrentLevelConfig").GetValue(progress), Is.SameAs(puzzle));
        Assert.That(Get(progress, "currentPuzzleSeed"), Is.EqualTo(seed));

        var retryBoard = (Component)UnityEngine.Object.FindFirstObjectByType(GameType("GameManager"));
        Call(retryBoard, "OnContinueButtonPressed");
        yield return WaitFor(() => retryBoard == null, "Playtest Continue scene reload");
        Assert.That(progress.GetType().GetProperty("CurrentLevelConfig").GetValue(progress), Is.Not.SameAs(puzzle));
        Assert.That(Get(progress, "currentLevelIndex"), Is.EqualTo(1));
        Assert.That(Campaign(), Is.EqualTo(campaignBefore));

        var pauseMenu = (Component)UnityEngine.Object.FindFirstObjectByType(GameType("PauseMenuController"));
        Call(pauseMenu, "QuitToMainMenu");
        yield return WaitFor(() => SceneManager.GetActiveScene().name == "MainMenu", "MainMenu load");
        Assert.That(ActiveProgress(), Is.Not.SameAs(progress));
        Assert.That(Get(ActiveProgress(), "isPlaytest"), Is.False);
        Assert.That(Campaign(), Is.EqualTo(campaignBefore));
        UnityEngine.Random.state = savedRandom;
    }

    [UnityTest]
    public IEnumerator CampaignStartsResumesAndAdvancesThroughAllChaptersWithTemporarySaves()
    {
        var originalRandom = UnityEngine.Random.state;
        UnityEngine.Random.InitState(101);
        string prefix = "NoVacancy.Tests." + Guid.NewGuid().ToString("N") + ".";
        string levelKey = prefix + "CurrentStoryLevel";
        string seedKey = prefix + "CurrentPuzzleSeed";
        string unlockKey = prefix + "HighestUnlockedLevel";
        var protectedKeys = new[] { "CurrentStoryLevel", "CurrentPuzzleSeed", "HighestUnlockedLevel" }
            .Concat(Enumerable.Range(0, 24).Select(i => "LevelStars_" + i)).ToArray();
        int[] originalValues = protectedKeys.Select(key => PlayerPrefs.GetInt(key, int.MinValue)).ToArray();
        Component progress = null;
        object Puzzle() => progress.GetType().GetProperty("CurrentLevelConfig").GetValue(progress);

        try
        {
            yield return SceneManager.LoadSceneAsync("MainMenu");
            progress = ActiveProgress();
            Assert.That(Get(progress, "chapterCatalog"), Is.SameAs(LoadChapterCatalog()));
            Set(progress, "campaignSavePrefix", prefix);
            var menu = (Component)UnityEngine.Object.FindFirstObjectByType(GameType("MainMenuUI"));
            Call(menu, "NewGame");
            yield return WaitFor(() => SceneManager.GetActiveScene().name == "GameScene", "New campaign");
            Assert.That(Get(progress, "currentChapterIndex"), Is.EqualTo(0));
            Assert.That(Get(progress, "currentLevelIndex"), Is.EqualTo(0));
            Assert.That(PlayerPrefs.GetInt(levelKey, -1), Is.EqualTo(0));
            Assert.That(PlayerPrefs.GetInt(seedKey, 0), Is.Positive);

            Call(progress, "CompleteCurrentLevel", 5);
            Assert.That(PlayerPrefs.GetInt(prefix + "LevelStars_0", -1), Is.EqualTo(5));
            Assert.That(PlayerPrefs.GetInt(unlockKey, -1), Is.EqualTo(1));
            object first = Puzzle();
            Call(progress, "ContinueToNextLevel");
            Assert.That(Puzzle(), Is.Not.SameAs(first));
            Assert.That(PlayerPrefs.GetInt(levelKey, -1), Is.EqualTo(1));
            yield return null;

            for (int chapter = 0; chapter < 3; chapter++)
            {
                int finalLevel = chapter * 6 + 5;
                PlayerPrefs.DeleteKey(prefix + "CampaignRecords"); // Import a legacy checkpoint.
                PlayerPrefs.SetInt(levelKey, finalLevel);
                PlayerPrefs.SetInt(seedKey, 101);
                Call(progress, "ContinueGame");
                Assert.That(Get(progress, "currentChapterIndex"), Is.EqualTo(chapter));
                Assert.That(Get(progress, "currentLevelIndex"), Is.EqualTo(5));
                Assert.That(Get(progress, "currentPuzzleSeed"), Is.EqualTo(101));
                object last = Puzzle();
                yield return null;

                Call(progress, "CompleteCurrentLevel", 1);
                Call(progress, "ContinueToNextLevel");
                Assert.That(Puzzle(), Is.Not.SameAs(last));
                Assert.That(Get(progress, "currentChapterIndex"), Is.EqualTo(chapter + 1));
                Assert.That(Get(progress, "currentLevelIndex"), Is.EqualTo(0));
                Assert.That(PlayerPrefs.GetInt(levelKey, -1), Is.EqualTo(finalLevel + 1));
                yield return null;
            }
            Assert.That(protectedKeys.Select(key => PlayerPrefs.GetInt(key, int.MinValue)), Is.EqualTo(originalValues));
        }
        finally
        {
            PlayerPrefs.DeleteKey(levelKey);
            PlayerPrefs.DeleteKey(seedKey);
            PlayerPrefs.DeleteKey(unlockKey);
            PlayerPrefs.DeleteKey(prefix + "CampaignRecords");
            foreach (int i in new[] { 0, 5, 11, 17 })
                PlayerPrefs.DeleteKey(prefix + "LevelStars_" + i);
            PlayerPrefs.Save();
            UnityEngine.Random.state = originalRandom;
            if (progress != null)
            {
                if (Puzzle() is UnityEngine.Object puzzle)
                    UnityEngine.Object.DestroyImmediate(puzzle);
                UnityEngine.Object.DestroyImmediate(progress.gameObject);
            }
        }
    }

    [UnityTest]
    public IEnumerator DirectSceneCanSelectChapterThreeMilestoneWithCampaignUnlocks()
    {
        var previous = ActiveProgress();
        if (previous != null)
            UnityEngine.Object.DestroyImmediate(previous.gameObject);

        var catalog = LoadChapterCatalog();
        object chapter = ((IList)Get(catalog, "chapters"))[2];
        var random = UnityEngine.Random.state;
        UnityEngine.Random.InitState(303);

        void SelectTestChapter(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "GameScene")
                return;

            SceneManager.sceneLoaded -= SelectTestChapter;
            var board = (Component)UnityEngine.Object.FindFirstObjectByType(GameType("GameManager"));
            Set(board, "testChapter", chapter);
            Set(board, "enableLevelPlaytesting", true);
            Set(board, "testLevelNumber", 5);
            Set(board, "skipIntroDuringTesting", true);
        }

        SceneManager.sceneLoaded += SelectTestChapter;
        try
        {
            yield return SceneManager.LoadSceneAsync("GameScene");
            yield return WaitFor(() =>
            {
                var board = (Component)UnityEngine.Object.FindFirstObjectByType(GameType("GameManager"));
                return board != null && HandCards(board).Length > 0;
            }, "Direct Chapter 3 playtest board");
            var progress = ActiveProgress();
            Assert.That(Get(progress, "chapterCatalog"), Is.SameAs(catalog));
            Assert.That(Get(progress, "isPlaytest"), Is.True);
            Assert.That(Get(progress, "currentChapterIndex"), Is.EqualTo(2));
            Assert.That(Get(progress, "currentLevelIndex"), Is.EqualTo(4));
            var puzzle = progress.GetType().GetProperty("CurrentLevelConfig").GetValue(progress);
            Assert.That(((IList)Get(puzzle, "guests")).Count, Is.EqualTo(10));

            var settings = Track((ScriptableObject)progress.GetType().GetMethod("CreateSettingsForCurrentLevel", PrivateInstance)
                .Invoke(progress, new[] { chapter, (object)2, (object)4 }));
            var rules = Get(settings, "ruleset");
            var requirements = ((IList)Get(rules, "allowedRequirements")).Cast<object>().Select(Convert.ToInt32);
            Assert.That(requirements, Is.EquivalentTo(new[] { 0, 1 }));
            Assert.That(((IList)Get(settings, "requiredGuestInteractions")).Cast<object>().Select(Convert.ToInt32),
                Is.EqualTo(new[] { 2 }), "Only the authored Pets interaction is required at this milestone.");

            Call(progress, "EndPlaytest");
            yield return SceneManager.LoadSceneAsync("MainMenu");
            Assert.That(Get(ActiveProgress(), "isPlaytest"), Is.False);
        }
        finally
        {
            SceneManager.sceneLoaded -= SelectTestChapter;
            UnityEngine.Random.state = random;
        }
    }

    [UnityTest]
    public IEnumerator ChapterFourCanReturnAllSixteenGuestsAndReorderTheHand()
    {
        yield return SceneManager.LoadSceneAsync("MainMenu");
        var progress = ActiveProgress();
        Set(progress, "isPlaytest", true);
        PrepareHandTest(progress);
        progress.GetType().GetMethod("LoadGeneratedLevel", PrivateInstance)
            .Invoke(progress, new object[] { 3, 4, 1097, false, false });
        Component board = null;
        yield return WaitFor(() =>
        {
            board = (Component)UnityEngine.Object.FindFirstObjectByType(GameType("GameManager"));
            return board != null;
        }, "Load the sixteen-guest Chapter 4 puzzle");
        bool Busy() => (bool)Get(board, "isBusy");
        object hand = Get(board, "handManager");
        int refillThreshold = (int)hand.GetType().GetProperty("RefillThreshold").GetValue(hand);
        yield return WaitFor(() => HandCards(board).Length == refillThreshold && !Busy(), "Chapter 4 opening draw");

        var queue = (ICollection)Get(board, "guestQueue");
        var rooms = ((IList)Get(board, "roomSlots")).Cast<Component>()
            .Where(room => (bool)room.GetType().GetProperty("CanAcceptGuest").GetValue(room)).ToArray();
        Component Occupant(Component room) => (Component)room.GetType().GetProperty("CurrentCard").GetValue(room);
        string CardId(Component card) => (string)card.GetType().GetProperty("CardId").GetValue(card);

        var originalGuestData = ((IList)Get(progress.GetType().GetProperty("CurrentLevelConfig").GetValue(progress),
            "guests")).Cast<object>().ToArray();
        Assert.That(originalGuestData.Length, Is.EqualTo(16));
        foreach (var room in rooms.Take(originalGuestData.Length))
        {
            var card = HandCards(board)[0];
            Call(board, "OnGuestCardDropped", card, room, false, -1);
            yield return WaitFor(() => !Busy(), "Assign a waiting guest");
            Assert.That(Occupant(room), Is.SameAs(card));
        }

        var assigned = rooms.Select(Occupant).Where(card => card != null).ToArray();
        Assert.That(assigned.Select(CardId), Is.EqualTo(Enumerable.Range(1, 16).Select(i => $"CARD_{i:D3}")));
        Assert.That(queue.Count, Is.Zero);

        foreach (var card in assigned)
        {
            Call(board, "OnGuestCardRightClicked", card);
            yield return WaitFor(() => !Busy(), "Return a guest to the expanding hand");
        }

        Assert.That(rooms.Select(Occupant).All(card => card == null), Is.True);
        Assert.That(HandCards(board), Is.EqualTo(assigned));
        Assert.That(queue.Count, Is.Zero);

        var first = assigned[0];
        var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        Call(first, "OnBeginDrag", pointer);
        var area = (RectTransform)Get(UnityEngine.Object.FindFirstObjectByType(GameType("HandDropZone")), "dropArea");
        pointer.position = RectTransformUtility.WorldToScreenPoint(null,
            area.TransformPoint(area.rect.xMax - 5f, area.rect.center.y, 0f));
        Call(first, "OnDrag", pointer);
        Call(first, "OnEndDrag", pointer);
        yield return WaitFor(() => !Busy(), "Reorder an overlapping hand");
        Assert.That(HandCards(board), Is.EqualTo(assigned.Skip(1).Append(first)));
        Assert.That(queue.Count, Is.Zero);
        Call(progress, "EndPlaytest");
        yield return SceneManager.LoadSceneAsync("MainMenu");
    }

    private static object Call(object target, string method, params object[] args) =>
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public).Invoke(target, args);

    private static Component ActiveProgress() => (Component)GameType("LevelProgressManager")
        .GetProperty("Instance", BindingFlags.Static | BindingFlags.Public).GetValue(null);

    private static Component[] HandCards(Component board) =>
        ((IEnumerable)Call(Get(board, "handManager"), "GetCards")).Cast<Component>().ToArray();

    private static IEnumerator WaitFor(Func<bool> ready, string operation)
    {
        float deadline = Time.realtimeSinceStartup + 15;
        while (!ready() && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.That(ready(), Is.True, operation);
    }

    private static bool HasSolution(IList rooms, IList guests) =>
        (bool)GameType("LevelValidator").GetMethod("HasSolution").Invoke(null, new object[] { rooms, guests });

    private static bool HasMeaningfulInteractions(IList rooms, IList guests, IList interactions) =>
        (bool)GameType("LevelValidator").GetMethod("HasMeaningfulRequiredInteractions")
            .Invoke(null, new object[] { rooms, guests, interactions });
}
#endif
