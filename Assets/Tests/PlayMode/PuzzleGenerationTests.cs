#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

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

    private static bool HasSolution(IList rooms, IList guests) =>
        (bool)GameType("LevelValidator").GetMethod("HasSolution").Invoke(null, new object[] { rooms, guests });

    private static bool HasMeaningfulInteractions(IList rooms, IList guests, IList interactions) =>
        (bool)GameType("LevelValidator").GetMethod("HasMeaningfulRequiredInteractions")
            .Invoke(null, new object[] { rooms, guests, interactions });
}
#endif
