using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class LevelDifficultyStep
{
    [Range(1, 8)]
    public int startingLevel = 1;

    [Header("Difficulty")]
    public int guestCount = 2;
    public int minPreferencesPerGuest = 1;
    public int maxPreferencesPerGuest = 1;

    [Header("Closed Rooms By Floor")]
    public List<ClosedRoomRule> closedRoomRules = new();

    [Header("Required Guest Interactions")]
    public List<GuestInteractionType> requiredGuestInteractions = new();

    [Header("New Room Traits")]
    public List<RoomTrait> unlockRoomTraits = new();

    [Header("New Guest Behaviors")]
    public List<GuestBehaviorTrait> unlockBehaviors = new();

    [Header("New Guest Requirements")]
    public List<GuestRequirement> unlockRequirements = new();

    [Header("Mechanics")]
    public bool unlockFloorPreferences;
    public bool unlockAdjacencyRules;
    public bool unlockBehaviorTraits;
    public bool unlockGuestRequirements;
}

[CreateAssetMenu(
    fileName = "ChapterConfig",
    menuName = "No Vacancy/Chapter Config")]
public class ChapterConfig : ScriptableObject
{
    public string chapterName;

    [Header("Chapter Settings")]
    [Min(1)]
    public int levelCount = 5;

    public LevelGeneratorSettings baseGeneratorSettings;

    [Header("Difficulty Milestones")]
    public List<LevelDifficultyStep> difficultySteps = new();

    [Header("Chapter Introduction")]
    [Tooltip("Unique across the campaign. Keep this ID stable once released.")]
    public string chapterIntroductionId;
    public DialogueSequence chapterIntroduction;

    [Header("Mechanic Tutorials")]
    public List<ChapterTutorial> tutorials = new();

    internal int ActiveMilestoneStart(int level)
    {
        int start = 1;
        if (difficultySteps != null)
            foreach (var step in difficultySteps)
                if (step != null && step.startingLevel <= level)
                    start = Mathf.Max(start, step.startingLevel);

        return start;
    }

    internal bool IsValidTutorialLevel(ChapterTutorial tutorial) =>
        tutorial.level >= 1 && tutorial.level <= levelCount &&
        (tutorial.trigger == TutorialTrigger.Level ||
            (tutorial.trigger == TutorialTrigger.Milestone && difficultySteps != null &&
             difficultySteps.Exists(step => step != null &&
                 Mathf.Max(1, step.startingLevel) == tutorial.level)));

    private void OnValidate() => ValidateDialogue(new HashSet<string>());

    internal void ValidateDialogue(HashSet<string> ids)
    {
        if (chapterIntroduction != null || !string.IsNullOrWhiteSpace(chapterIntroductionId))
            ValidateEntry(chapterIntroductionId, chapterIntroduction, ids);
        if (tutorials == null)
            return;

        foreach (var tutorial in tutorials)
        {
            if (tutorial == null)
                continue;
            if (!IsValidTutorialLevel(tutorial))
                Debug.LogWarning($"{name}: Tutorial '{tutorial.id}' has an invalid level or milestone.", this);
            ValidateEntry(tutorial.id, tutorial.sequence, ids);
        }
    }

    private void ValidateEntry(string id, DialogueSequence sequence, HashSet<string> ids)
    {
        if (!ChapterDialogue.IsValidId(id))
            Debug.LogWarning($"{name}: Dialogue needs a stable, nonblank, nonreserved ID.", this);
        else if (!ids.Add(id))
            Debug.LogWarning($"{name}: Duplicate dialogue ID '{id}'.", this);

        if (sequence == null)
            Debug.LogWarning($"{name}: Dialogue '{id}' is missing a sequence.", this);
        else if (!sequence.HasPlayableLines)
            Debug.LogWarning($"{name}: Dialogue '{id}' has an empty sequence.", this);
    }
}