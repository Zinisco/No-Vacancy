#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public partial class PuzzleGenerationTests
{
    [UnityTest]
    public IEnumerator ProximityIsHiddenOnlyInRoomHeaders()
    {
        RemoveProgress();
        yield return SceneManager.LoadSceneAsync("MainMenu");
        var progress = ActiveProgress();
        Set(progress, "isPlaytest", true);
        DialogueCall(progress, "LoadGeneratedLevel", 1, 2, 102, false, false);
        yield return WaitFor(() => ActiveBoard() != null && HandCards(ActiveBoard()).Length > 0 &&
            BoardIdle(ActiveBoard()), "Chapter two hand");
        var board = ActiveBoard();
        var rooms = TutorialRooms(board).Where(IsGuestRoom).ToArray();
        var tip = (Component)UnityEngine.Object.FindFirstObjectByType(GameType("TraitTooltipPanel"));
        bool HasLabel(string label) => ((Transform)Get(tip, "panel")).GetComponentsInChildren<Component>()
            .Any(c => c.GetType().GetProperty("text")?.GetValue(c) as string == label);

        foreach (string name in new[] { "NearElevator", "NearStairs" })
        {
            var trait = Enum.Parse(GameType("RoomTrait"), name);
            var label = name.Replace("Near", "Near ");
            var room = rooms.First(r => (bool)Call(r, "HasTrait", trait));
            var other = rooms.First(r => !(bool)Call(r, "HasTrait", trait));
            var sprite = (Sprite)Call(Get(room, "traitIconDatabase"), "GetIcon", trait);
            Assert.That(sprite, Is.Not.Null);
            var header = (Transform)Get(room, "traitIconContainer");
            Assert.That(DialogueCall(room, "TutorialAmenity", trait), Is.EqualTo(room.transform));
            Call(tip, "ShowRoom", room);
            Assert.That(HasLabel(label), Is.True, label);
            var card = HandCards(board)[0];
            var guest = Json("LevelGuestEntry", "{\"preferredTraits\":[" + (int)trait + "]}");
            foreach (var field in new[] { "preferredTraits", "preferredFloorPreferences", "requirements",
                         "behaviorTraits", "adjacencyPreferences" })
                Call(card, "Set" + char.ToUpperInvariant(field[0]) + field.Substring(1), Get(guest, field));
            yield return null;
            Assert.That(((Transform)Get(card, "guestIconContainer")).GetComponentsInChildren<Image>()
                .Any(i => i.sprite == sprite), Is.True);
            Call(tip, "ShowGuest", card);
            Assert.That(HasLabel(label), Is.True, label);
            Assert.That(Call(card, "IsPerfectMatch", room), Is.True);
            Assert.That(Call(card, "IsPerfectMatch", other), Is.False);
            void CheckHeader()
            {
                Assert.That(header.GetComponentsInChildren<Image>().Any(i => i.sprite == sprite), Is.False);
                Assert.That(header.childCount, Is.EqualTo(((IList)Get(room, "traits")).Count - 1));
            }
            CheckHeader();
            Call(board, "OnGuestCardDropped", card, room, false, -1);
            yield return WaitFor(() => (bool)Call(room, "HasCard") && BoardIdle(board), "Occupied room");
            CheckHeader();
        }
        Call(progress, "EndPlaytest");
        yield return SceneManager.LoadSceneAsync("MainMenu");
    }
}
#endif
