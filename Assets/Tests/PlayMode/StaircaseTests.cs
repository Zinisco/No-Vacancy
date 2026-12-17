#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

public partial class PuzzleGenerationTests
{
    private static object NearStairsTrait => Enum.Parse(GameType("RoomTrait"), "NearStairs");
    private static bool HasStairs(object room) => ((IList)Get(room, "traits")).Contains(NearStairsTrait);

    [Test]
    public void StairProximityUsesPhysicalEndsEvenWhenAnEndRoomIsClosed()
    {
        var settings = NewGeneratorSettings();
        Set(settings, "floorCount", 3);
        Set(settings, "roomsPerFloor", 6);
        Set(settings, "elevatorColumnIndex", 3);
        Set(settings, "ruleset", Json("LevelRuleset", "{\"allowedTraits\":[0,2,11]}"));
        ((IList)Get(settings, "closedRoomRules")).Add(Json("ClosedRoomRule", "{\"floorIndex\":2,\"closedRoomCount\":6}"));
        var random = UnityEngine.Random.state;
        try
        {
            UnityEngine.Random.InitState(101);
            var slots = (IList)GameType("LevelGenerator").GetMethod("GenerateRooms").Invoke(null, new object[] { settings });
            Assert.That(slots.Count, Is.EqualTo(21));
            foreach (var floor in slots.Cast<object>().GroupBy(r => (int)Get(r, "floorIndex")))
            {
                Assert.That(floor.Where(HasStairs).Select(r => Get(r, "columnIndex")), Is.EqualTo(new[] { 0, 6 }));
                var elevator = floor.Single(r => Convert.ToInt32(Get(r, "slotType")) == 1);
                Assert.That(Get(elevator, "columnIndex"), Is.EqualTo(3));
                Assert.That(((IList)Get(elevator, "traits")).Count, Is.Zero);
                Assert.That(floor.Where(r => ((IList)Get(r, "traits")).Cast<object>().Any(t => Convert.ToInt32(t) == 5))
                    .Select(r => Get(r, "columnIndex")), Is.EqualTo(new[] { 2, 4 }));
                if (floor.Key == 2)
                    Assert.That(floor.Where(HasStairs).All(r => Convert.ToInt32(Get(r, "availability")) == 1), Is.True);
            }
        }
        finally
        {
            UnityEngine.Random.state = random;
        }
    }

    [Test]
    public void StairsRemainDecorationAndRuntimeSatisfactionAgreesWithTheSolver()
    {
        var board = NewBoard();
        const string outer = "{\"floorIndex\":1,\"columnIndex\":0,\"traits\":[11]}";
        const string interior = "{\"floorIndex\":1,\"columnIndex\":1,\"traits\":[]}";
        const string upper = "{\"floorIndex\":2,\"columnIndex\":0,\"traits\":[11]}";
        var outerRoom = AddRoom(board, outer);
        var interiorRoom = AddRoom(board, interior);
        var upperRoom = AddRoom(board, upper);
        DialogueCall(outerRoom, "AddStaircase", -1);
        var tile = outerRoom.transform.Find("Staircase");
        Assert.That(tile.GetComponent(GameType("RoomSlot")), Is.Null);
        Assert.That(tile.GetComponentsInChildren<Graphic>().All(image => !image.raycastTarget), Is.True);
        Assert.That(Call(outerRoom, "IsAdjacentTo", interiorRoom), Is.True);
        Assert.That(Call(outerRoom, "IsAdjacentTo", upperRoom), Is.False);
        Assert.That(Call(outerRoom, "IsNoiseAdjacentTo", upperRoom), Is.True);
        Assert.That(Call(interiorRoom, "IsNoiseAdjacentTo", upperRoom), Is.False);

        const string guest = "{\"guestName\":\"Fixture\",\"preferredTraits\":[11],\"adjacencyPreferences\":[{\"type\":1}]}";
        var card = AddCard(board, outerRoom, "Fixture", guest);
        Assert.That(Call(card, "IsPerfectMatch", outerRoom), Is.True);
        Assert.That(Call(card, "IsPerfectMatch", interiorRoom), Is.False);
        Assert.That(interiorRoom.GetType().GetProperty("CanAcceptGuest").GetValue(interiorRoom), Is.True);

        var rooms = ListOf("GeneratedRoomData");
        var guests = ListOf("GeneratedGuestData");
        rooms.Add(Json("GeneratedRoomData", outer));
        guests.Add(Json("GeneratedGuestData", guest));
        Assert.That(HasSolution(rooms, guests), Is.True);
        rooms[0] = Json("GeneratedRoomData", interior);
        Assert.That(HasSolution(rooms, guests), Is.False);
    }

    [Test]
    public void CampaignUnlocksNearStairsAtChapterTwoLevelThreeAndKeepsItUnlocked()
    {
        var progress = NewManager();
        var catalog = LoadChapterCatalog();
        var chapters = (IList)Get(catalog, "chapters");
        Set(progress, "chapterCatalog", catalog);
        for (int c = 0; c < chapters.Count; c++)
        for (int l = 0; l < 6; l++)
        {
            var settings = Track((ScriptableObject)DialogueCall(progress, "CreateSettingsForCurrentLevel", chapters[c], c, l));
            bool unlocked = ((IList)Get(Get(settings, "ruleset"), "allowedTraits")).Contains(NearStairsTrait);
            Assert.That(unlocked, Is.EqualTo(c > 1 || c == 1 && l >= 2), $"Chapter {c + 1} Level {l + 1}");
        }
    }

    [TestCase(1003, true)]
    [TestCase(1001, false)]
    public void MultipleNearStairsGuestsGenerateDeterministicallyAndHaveACompleteSolution(int seed, bool legacy)
    {
        var progress = NewManager();
        var catalog = LoadChapterCatalog();
        Set(progress, "chapterCatalog", catalog);
        var chapter = ((IList)Get(catalog, "chapters"))[1];
        var settings = Track((ScriptableObject)DialogueCall(progress, "CreateSettingsForCurrentLevel", chapter, 1, 2));
        Set(settings, "legacyGeneration", legacy);
        var method = GameType("RuntimeLevelGenerator").GetMethod("TryGenerate");
        object[] args = {settings, seed, 300, null, 0, null};
        Assert.That(method.Invoke(null, args), Is.True);
        var first = Track((ScriptableObject)args[3]);
        args = new object[] {settings, seed, 300, null, 0, null};
        Assert.That(method.Invoke(null, args), Is.True);
        var second = Track((ScriptableObject)args[3]);
        Assert.That(JsonUtility.ToJson(second), Is.EqualTo(JsonUtility.ToJson(first)));

        var rooms = ListOf("GeneratedRoomData");
        var guests = ListOf("GeneratedGuestData");
        foreach (object room in (IList)Get(first, "rooms"))
            rooms.Add(Json("GeneratedRoomData", JsonUtility.ToJson(room)));
        foreach (object guest in (IList)Get(first, "guests"))
            guests.Add(Json("GeneratedGuestData", JsonUtility.ToJson(guest)));
        Assert.That(guests.Cast<object>().Count(g => ((IList)Get(g, "preferredTraits")).Contains(NearStairsTrait)), Is.GreaterThanOrEqualTo(2));
        Assert.That(HasSolution(rooms, guests), Is.True);
    }
}
#endif

