#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.EventSystems;

public partial class PuzzleGenerationTests
{
    [UnityTest]
    public IEnumerator PhoneSpeakersAndInspection() => IsolatedCampaign(PhoneAndOpening);

    private IEnumerator PhoneAndOpening(Component p, string prefix)
    {
        Call(p, "StartNewGame");
        yield return WaitFor(() => IsPlaying(ActiveDialogue()), "Title card");
        var dialogue = ActiveDialogue();
        Assert.That(Get(dialogue, "speaker"), Is.Null);
        Call(dialogue, "Skip");
        yield return WaitFor(() => Get(dialogue, "currentSequence") != null, "Phone conversation");
        var tag = (Component)Get(dialogue, "speaker");
        Assert.That(ReadProperty(tag, "text"), Is.EqualTo("Dad"));
        Assert.That(((RectTransform)Get(dialogue, "skipRect")).anchorMin, Is.EqualTo(Vector2.right));
        Call(dialogue, "Skip");
        Assert.That(tag.gameObject.activeSelf, Is.False);
        yield return WaitFor(() => TutorialActive(ActiveTutorial()), "Opening");
        yield return null;
        var board = ActiveBoard();
        var room = TutorialRooms(board).First(IsGuestRoom);
        var guest = HandCards(board)[0];
        Call(board, "OnGuestCardLeftClicked", guest);
        var tip = UnityEngine.Object.FindFirstObjectByType(GameType("TraitTooltipPanel"));
        Assert.That(ReadProperty(Get(tip, "subtitleText"), "text"), Is.EqualTo("Guest Preferences"));
        Call(board, "OnRoomLeftClicked", room);
        Assert.That(ReadProperty(Get(tip, "subtitleText"), "text"), Is.EqualTo("Amenities"));
        Assert.That(Occupant(room), Is.Null);
        Assert.That(Get(board, "selectedCard"), Is.Null);
        DialogueCall(ActiveTutorial(), "Skip");
        yield return null;
        yield return null;
        var story = TestDialogue();
        var lines = (IList)Get(story, "lines");
        Set(lines[0], "speaker", "A");
        lines.Add(Json("DialogueLine", "{\"text\":\"Test\",\"speaker\":\"B\"}"));
        lines.Add(Json("DialogueLine", "{\"text\":\"Test\"}"));
        Set(dialogue, "typeSpeed", 0f);
        Assert.That(Call(dialogue, "Play", story, null, null, null), Is.True);
        Assert.That(ReadProperty(tag, "text"), Is.EqualTo("A"));
        yield return null;
        DialogueCall(dialogue, "Advance");
        Assert.That(ReadProperty(tag, "text"), Is.EqualTo("B"));
        yield return null;
        DialogueCall(dialogue, "Advance");
        Assert.That(tag.gameObject.activeSelf, Is.False);
        Call(dialogue, "Skip");
    }

    [UnityTest]
    public IEnumerator RequirementsWaitForVisibleGuestAndPersist() => IsolatedCampaign(RequirementsFlow);

    private static IEnumerator RequirementsFlow(Component p, string prefix)
    {
        PlayerPrefs.SetInt(prefix + "CurrentStoryLevel", 2);
        PlayerPrefs.SetInt(prefix + "CurrentPuzzleSeed", 1000);
        Call(p, "ContinueGame");
        yield return ReadyForGuests(null);
        Assert.That(TutorialActive(ActiveTutorial()), Is.False);
        Assert.That(PlayerPrefs.GetString(prefix + "TutorialCompletion"), Does.Not.Contain("ch01_cleanliness"));
        PlayerPrefs.DeleteKey(prefix + "CampaignRecords");
        PlayerPrefs.SetInt(prefix + "CurrentPuzzleSeed", 1014);
        Call(p, "ContinueGame");
        yield return WaitFor(() => TutorialActive(ActiveTutorial()), "Requirement lesson");
        yield return null;
        var tutorial = ActiveTutorial();
        var target = ((IList)Get(tutorial, "targets")).Cast<Transform>().Single();
        var card = HandCards(ActiveBoard()).First(g => target.IsChildOf(g.transform));
        Assert.That(target.IsChildOf((Transform)Get(card, "interactionIconContainer")));
        Call(ActiveBoard(), "OnGuestCardLeftClicked", card);
        var tip = UnityEngine.Object.FindFirstObjectByType(GameType("TraitTooltipPanel"));
        Assert.That(((GameObject)Get(tip, "root")).activeInHierarchy);
        DialogueCall(tutorial, "Next");
        Assert.That(PlayerPrefs.GetString(prefix + "TutorialCompletion"), Does.Contain("ch01_cleanliness"));
        var board = ActiveBoard();
        Call(p, "ContinueGame");
        yield return ReadyForGuests(board);
        Assert.That(TutorialActive(ActiveTutorial()), Is.False);
    }

    [UnityTest]
    public IEnumerator HistoricalPuzzleAndCurrentGenerationRemainDistinct() => IsolatedCampaign(GenerationVersions);

    private IEnumerator GenerationVersions(Component p, string prefix)
    {
        PlayerPrefs.SetInt(prefix + "CurrentStoryLevel", 8);
        PlayerPrefs.SetInt(prefix + "CurrentPuzzleSeed", 1007);
        Call(p, "ContinueGame");
        yield return ReadyForGuests(null);
        string historical = PuzzleJson(p);
        using (var sha = System.Security.Cryptography.SHA256.Create())
            Assert.That(System.BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(historical))).Replace("-", ""),
                Is.EqualTo("C6C646D3FAE67D98C0A0342857517F7E7C4371B12A654541A65D7D38A2256122"));
        Call(p, "CompleteCurrentLevel", 4);
        var board = ActiveBoard();
        Assert.That(Call(p, "TryReplay", 1, 3), Is.True);
        yield return ReadyForGuests(board);
        Assert.That(PuzzleJson(p), Is.EqualTo(historical));
        Assert.That(Call(p, "BestStars", 1, 3), Is.EqualTo(4));
        var chapter = ((IList)Get(LoadChapterCatalog(), "chapters"))[3];
        var settings = Track((ScriptableObject)DialogueCall(p, "CreateSettingsForCurrentLevel", chapter, 3, 5));
        bool stairs = false, noise = false, second = false, third = false;
        for (int seed = 1000; seed < 1012; seed++)
        {
            object[] args = { settings, seed, 300, null, 0, null };
            Assert.That(GameType("RuntimeLevelGenerator").GetMethod("TryGenerate").Invoke(null, args), Is.True);
            var puzzle = Track((ScriptableObject)args[3]);
            var rooms = ListOf("GeneratedRoomData");
            var guests = ListOf("GeneratedGuestData");
            foreach (object r in (IList)Get(puzzle, "rooms"))
            {
                rooms.Add(Json("GeneratedRoomData", JsonUtility.ToJson(r)));
                if (!((IList)Get(r, "traits")).Cast<object>().Any(t => t.ToString() == "ScenicView"))
                    continue;
                int floor = (int)Get(r, "floorIndex");
                Assert.That(floor, Is.GreaterThan(1));
                second |= floor == 2;
                third |= floor == 3;
            }
            foreach (object g in (IList)Get(puzzle, "guests"))
            {
                guests.Add(Json("GeneratedGuestData", JsonUtility.ToJson(g)));
                bool near = ((IList)Get(g, "preferredTraits")).Contains(NearStairsTrait);
                bool sensitive = ((IList)Get(g, "requirements")).Cast<object>().Any(t => t.ToString() == "HatesElevatorNoise");
                Assert.That(near && sensitive, Is.False);
                stairs |= near;
                noise |= sensitive;
            }
            Assert.That(HasSolution(rooms, guests));
        }
        Assert.That(stairs && noise && second && third);
    }

    private static IEnumerator ResumeAssignments(Component p)
    {
        var board = ActiveBoard();
        var rooms = TutorialRooms(board).Where(IsGuestRoom).ToArray();
        var occupants = rooms.Select(Occupant).ToArray();
        var hand = HandCards(board);
        string puzzle = PuzzleJson(p);
        var seed = ReadProperty(p, "ActiveSeed");
        Assert.That(Get(board, "levelSubmitted"), Is.True);
        Assert.That(GameObject.Find("Results shield"), Is.Not.Null);
        PressMenu("KeepArranging");
        yield return null;
        Assert.That(Get(board, "levelSubmitted"), Is.False);
        Assert.That(rooms.Select(Occupant), Is.EqualTo(occupants));
        Assert.That(HandCards(board), Is.EqualTo(hand));
        Assert.That(PuzzleJson(p), Is.EqualTo(puzzle));
        Assert.That(ReadProperty(p, "ActiveSeed"), Is.EqualTo(seed));
        Assert.That(TutorialActive(ActiveTutorial()), Is.False);
        var guest = occupants.First(x => x != null);
        var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        Call(guest, "OnBeginDrag", pointer);
        Assert.That(Get(board, "draggingCard"), Is.SameAs(guest));
        Call(guest, "OnCancel", null as BaseEventData);
        yield return WaitFor(() => BoardIdle(board), "Cancel restored drag");
    }

    [UnityTest]
    public IEnumerator KeepArrangingImprovesOnlyThisLevel() => IsolatedCampaign(RepeatSubmission);

    private static IEnumerator RepeatSubmission(Component p, string prefix)
    {
        PlayerPrefs.SetInt(prefix + "CurrentStoryLevel", 1);
        PlayerPrefs.SetInt(prefix + "CurrentPuzzleSeed", 1000);
        Call(p, "ContinueGame");
        yield return ReadyForGuests(null);
        var board = ActiveBoard();
        var hand = HandCards(board);
        var rooms = TutorialRooms(board).Where(IsGuestRoom).ToArray();
        var pairs = (from a in rooms from b in rooms where a != b select new[] {a, b}).ToArray();
        foreach (int matches in new[] { 1, 0, 2 })
        {
            var pair = pairs.First(r => Enumerable.Range(0, 2).Count(i => (bool)Call(hand[i], "IsPerfectMatch", r[i])) == matches);
            for (int i = 0; i < 2; i++)
            {
                if (Occupant(pair[i]) == hand[i])
                    continue;
                Call(board, "OnGuestCardDropped", hand[i], pair[i], false, -1);
                yield return WaitFor(() => BoardIdle(board) && Occupant(pair[i]) == hand[i], "Reassign");
            }
            Call(board, "OnSubmitButtonPressed");
            Assert.That(Call(p, "BestStars", 0, 2), Is.EqualTo(matches == 2 ? 5 : 2));
            Assert.That(ReadProperty(p, "CampaignStars"), Is.EqualTo(matches == 2 ? 5 : 2));
            Assert.That(ReadProperty(p, "CampaignDestination"), Is.EqualTo((0, 3)));
            if (matches < 2)
                yield return ResumeAssignments(p);
        }
        Assert.That(GameObject.Find("KeepArranging"), Is.Null);
        PressMenu("ContinueButton");
        yield return ReadyForGuests(board);
        Assert.That(ReadProperty(p, "ActiveLevelNumber"), Is.EqualTo(3));
        Assert.That(PlayerPrefs.GetString(prefix + "CampaignRecords"), Does.Contain("\"generatorVersion\":1"));
    }

    [UnityTest]
    public IEnumerator KeepArrangingFinalReplayAndInspector() => IsolatedCampaign(FinalArrangements);

    private IEnumerator FinalArrangements(Component p, string prefix)
    {
        var (catalog, chapters) = DialogueCatalog();
        SetEnding(catalog, TestDialogue());
        Set(p, "chapterCatalog", catalog);
        FinalCheckpoint(prefix);
        Call(p, "ContinueGame");
        yield return ReadyForGuests(null);
        foreach (string mode in new[] { "Campaign", "Replay", "Inspector" })
        {
            Assert.That(ReadProperty(p, "Session").ToString(), Is.EqualTo(mode));
            var board = ActiveBoard();
            string before = PlayerPrefs.GetString(prefix + "CampaignRecords");
            var count = ((IList)Get(ReadProperty(p, "CurrentLevelConfig"), "guests")).Count;
            yield return SubmitRooms(board, TutorialRooms(board).Where(IsGuestRoom).Take(count).ToArray());
            yield return ResumeAssignments(p);
            Call(board, "OnSubmitButtonPressed");
            Assert.That(Get(board, "levelSubmitted"), Is.True);
            Assert.That(IsPlaying(ActiveDialogue()), Is.False);
            Assert.That(PlayerPrefs.HasKey(prefix + "TutorialCompletion"), Is.False);
            if (mode == "Campaign")
            {
                string original = PuzzleJson(p);
                PressMenu("RetryButton");
                yield return ReadyForGuests(board);
                Assert.That(PuzzleJson(p), Is.EqualTo(original));
                Assert.That(TutorialRooms(ActiveBoard()).Where(IsGuestRoom).All(r => Occupant(r) == null));
                board = ActiveBoard();
                Assert.That(Call(p, "TryReplay", 3, 6), Is.True);
            }
            else if (mode == "Replay")
            {
                Assert.That(ReadProperty(p, "CampaignDestination"), Is.Null);
                Call(p, "StartTestLevel", chapters.Last(), 6, true, false);
            }
            else
            {
                Assert.That(PlayerPrefs.GetString(prefix + "CampaignRecords"), Is.EqualTo(before));
                break;
            }
            yield return ReadyForGuests(board);
        }
    }
}
#endif
