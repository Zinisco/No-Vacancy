using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "LevelGeneratorSettings", menuName = "No Vacancy/Level Generator Settings")]
public class LevelGeneratorSettings : ScriptableObject
{
    // Runtime-only compatibility for seeds accepted before Phase 4.5A.
    [System.NonSerialized] internal bool legacyGeneration;

    [Header("Output")]
    public string outputFolder = "Assets/Levels";
    public string levelNamePrefix = "GeneratedLevel";

    [Header("Ruleset")]
    public LevelRuleset ruleset = new LevelRuleset();

    [Header("Difficulty")]
    public PuzzleComplexity targetComplexity = PuzzleComplexity.Intro;

    [Header("Guests")]
    public int guestCount = 3;

    [Header("Required Guest Interactions")]
    public List<GuestInteractionType> requiredGuestInteractions = new();

    [Header("Room Availability")]
    public List<ClosedRoomRule> closedRoomRules = new();

    [Header("Elevator")]
    public ElevatorStatus elevatorStatus = ElevatorStatus.Working;

    [Header("Layout")]
    public int floorCount = 3;
    public int roomsPerFloor = 3;
    public bool topFloorFirst = false;

    [Tooltip("Column index where the elevator is inserted. 0 = before first room, 1 = after first room, etc.")]
    public int elevatorColumnIndex = 1;

    [Header("Generation")]
    public int minTraitsPerRoom = 1;
    public int maxTraitsPerRoom = 4;
    public int minPreferencesPerGuest = 1;
    public int maxPreferencesPerGuest = 3;

    [Header("Names")]
    public List<string> possibleGuestNames = new List<string>();

    void OnEnable()
    {
        if (possibleGuestNames == null || possibleGuestNames.Count == 0)
        {
            possibleGuestNames = new List<string>
            {
                "Alex","Avery","Blake","Casey","Chris","Drew","Evan","Finn","Gabe","Jack",
                "Jake","Jade","Joel","John","Jude","Kai","Kyle","Lane","Levi","Liam",
                "Luca","Luke","Milo","Nate","Noah","Owen","Reed","Rhett","Ryan","Sean",
                "Theo","Troy","Wade","Zane",

                "Ava","Chloe","Ella","Emma","Eva","Gia","Ivy","Jade","June","Kate",
                "Lana","Lena","Lila","Lily","Luna","Maya","Mia","Nina","Nora","Nova",
                "Rhea","Ruby","Sara","Skye","Tara","Vera","Zara"
            };
        }
    }
}