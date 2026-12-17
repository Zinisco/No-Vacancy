using System;
using System.Collections.Generic;
using UnityEngine;

public enum TutorialCompletionCondition { Next, GuestPlaced, AllGuestsAssigned, GuestArrived, Submitted }
public enum TutorialInteraction { Explanation, Action }
public enum TutorialTargetKind
{
    ReceptionGuest, GuestRoomPreference, GuestBehavior, GuestRequirement, GuestAdjacency, GuestFloor,
    LastPlacedGuest, AssignedGuest, RoomAmenity, Rooms, Elevators, Staircases, Reception, WaitingGuests,
    Submit, NeighborRooms, RequestedGuest, ExampleNeighbors, FloorRooms
}
public enum TutorialTargetPart { Whole, MatchingIcon, RoomPreferences, Satisfaction }
public enum TutorialNeighbors { Beside, Above, Below, AffectedByBehavior }

[Serializable]
public sealed class TutorialTarget
{
    public TutorialTargetKind kind;
    public TutorialTargetPart part;
    public RoomTrait trait;
    public GuestBehaviorTrait behavior;
    public GuestRequirement requirement;
    public GuestAdjacencyPreferenceType adjacency;
    public FloorPreference floor;
    public TutorialNeighbors neighbors;
    [Tooltip("For neighboring rooms, use a placed guest with the specified behavior instead of the latest placement.")]
    public bool useBehaviorSource;
    [Tooltip("Highlight every matching target instead of the first.")]
    public bool all;
}

[Serializable]
public sealed class InteractiveTutorialStep
{
    [TextArea(2, 5)] public string text;
    public AudioClip voice;
    public TutorialCompletionCondition completion;
    public TutorialInteraction interaction;
    [Tooltip("If no target is available, allow Next as a fallback for this action step.")]
    public bool requireTarget;
    public List<TutorialTarget> targets = new();
}

[CreateAssetMenu(menuName = "No Vacancy/Interactive Tutorial")]
public sealed class TutorialSequence : ScriptableObject
{
    public string id;
    public string speaker = "Dad";
    public List<InteractiveTutorialStep> steps = new();

    internal bool IsPlayable
    {
        get
        {
            if (!ChapterDialogue.IsValidId(id) || steps == null || steps.Count == 0 ||
                !steps.TrueForAll(step => step != null && !string.IsNullOrWhiteSpace(step.text) &&
                    (step.completion == TutorialCompletionCondition.Next || step.interaction == TutorialInteraction.Action)))
                return false;

            int submission = steps.FindIndex(step => step.completion == TutorialCompletionCondition.Submitted);
            return submission < 0 || submission == steps.Count - 1;
        }
    }
}

[Serializable]
public sealed class InteractiveTutorialEntry
{
    public TutorialSequence sequence;
    public TutorialTrigger trigger;
    [Min(1)] public int level = 1;
    public TutorialMechanic condition;
    [Tooltip("Wait until a real automatic refill brings a new guest into reception.")]
    public bool startOnAdditionalArrival;
    [Tooltip("Keep this lesson available for manual previews only, including in later chapters.")]
    public bool previewOnly;
    [Tooltip("Keep an unseen lesson eligible in subsequent chapters when its condition is met.")]
    public bool continueInLaterChapters;
    [Tooltip("Wait until an opening-step highlight actually resolves. Use for optional mechanics.")]
    public bool requireOpeningTarget;
}
