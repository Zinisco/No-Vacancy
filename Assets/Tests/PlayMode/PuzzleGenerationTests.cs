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

public class PuzzleGenerationTests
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
        var chapters = ListOf("ChapterConfig");
        foreach (string name in new[] { "One", "Two", "Three", "Four" })
            chapters.Add(AssetDatabase.LoadAssetAtPath($"Assets/Levels/Chapter{name}Config.asset", GameType("ChapterConfig")));

        Component manager = NewManager();
        Set(manager, "chapters", chapters);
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
        Set(chapter, "chapterName", "Failure fixture");
        Set(chapter, "baseGeneratorSettings", settings);
        Set(chapter, "levelCount", 2);
        ((IList)Get(chapter, "difficultySteps")).Add(Json("LevelDifficultyStep", "{\"startingLevel\":2,\"guestCount\":99}"));

        Component manager = NewManager();
        ((IList)Get(manager, "chapters")).Add(chapter);
        Set(manager, "currentPuzzleSeed", 654);
        var previousLevel = NewAsset("LevelConfig");
        var current = manager.GetType().GetProperty("CurrentLevelConfig");
        current.SetValue(manager, previousLevel);
        string[] keys = { "CurrentStoryLevel", "CurrentPuzzleSeed", "HighestUnlockedLevel", "LevelStars_0", "LevelStars_1" };
        int[] before = Array.ConvertAll(keys, key => PlayerPrefs.GetInt(key, int.MinValue));

        LogAssert.Expect(LogType.Error, new Regex("Could not generate chapter 'Failure fixture' level 2.*99 guests"));
        manager.GetType().GetMethod("ContinueToNextLevel").Invoke(manager, null);
        Assert.That(current.GetValue(manager), Is.SameAs(previousLevel));
        Assert.That(Get(manager, "currentChapterIndex"), Is.EqualTo(0));
        Assert.That(Get(manager, "currentLevelIndex"), Is.EqualTo(0));
        Assert.That(Get(manager, "currentPuzzleSeed"), Is.EqualTo(654));
        Assert.That(Array.ConvertAll(keys, key => PlayerPrefs.GetInt(key, int.MinValue)), Is.EqualTo(before));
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
    [TestCase(4, 2, 0, true)]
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
        Component board = null;
        yield return WaitFor(() =>
        {
            board = (Component)UnityEngine.Object.FindFirstObjectByType(GameType("GameManager"));
            return board != null && HandCards(board).Length > 0 && !(bool)Get(board, "isBusy");
        }, "GameScene initial draw");

        Component progress = ActiveProgress();
        object puzzle = progress.GetType().GetProperty("CurrentLevelConfig").GetValue(progress);
        int guestCount = ((IList)Get(puzzle, "guests")).Count;
        int seed = (int)Get(progress, "currentPuzzleSeed");
        object hand = Get(board, "handManager");
        int capacity = (int)hand.GetType().GetProperty("CurrentMaxHandSize").GetValue(hand);
        Assert.That(guestCount, Is.GreaterThan(capacity));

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
        Assert.That(HandCards(board).Length, Is.EqualTo(capacity));

        Component secondRoom = OpenRoom();
        Call(second, "OnBeginDrag", pointer);
        Call(second, "OnDrag", pointer);
        pointer.pointerCurrentRaycast = new RaycastResult { gameObject = secondRoom.gameObject };
        Call(second, "OnEndDrag", pointer);
        yield return WaitFor(() => !Busy(), "Drag placement and refill");
        Assert.That(Occupant(secondRoom), Is.SameAs(second));
        Assert.That(HandCards(board).Length, Is.EqualTo(capacity));

        Component swap = HandCards(board)[0];
        Call(board, "OnGuestCardDropped", swap, firstRoom, false, -1);
        yield return WaitFor(() => !Busy(), "Hand-to-room swap");
        Assert.That(Occupant(firstRoom), Is.SameAs(swap));
        Assert.That(HandCards(board), Does.Contain(first));
        Assert.That(HandCards(board).Length, Is.EqualTo(capacity));

        while (HandCards(board).Length > 0)
        {
            Component card = HandCards(board)[0];
            Component room = OpenRoom();
            Call(board, "OnGuestCardDropped", card, room, false, -1);
            yield return WaitFor(() => !Busy(), "Placement and automatic refill");
            Assert.That(Occupant(room), Is.SameAs(card));
            Assert.That(HandCards(board).Length, Is.LessThanOrEqualTo(capacity));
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
