using System;
using System.Linq;
using UnityEngine;

public enum TutorialTrigger { Level, Milestone }

public enum TutorialMechanic
{
    Always,
    NamedNeighbor,
    FloorPreference,
    CleanlinessRequirement,
    ElevatorNoiseRequirement,
    PartyNoise,
    Smoking,
    PetAllergy,
    ClosedRoom,
    BrokenElevator,
    WorkingElevator,
    DirtyRoom,
    NearStairs,
    PetNoise,
    ElevatorGuest
}

[Serializable]
public sealed class ChapterTutorial
{
    [Tooltip("Unique across the campaign. Keep this ID stable once released.")]
    public string id;
    public TutorialTrigger trigger;
    [Min(1)] public int level = 1;
    [Tooltip("Always plays at the trigger level. Other conditions wait for the first eligible puzzle in scope.")]
    public TutorialMechanic condition;
    public DialogueSequence sequence;

    internal bool IsPresent(LevelConfig puzzle) => IsPresent(condition, puzzle);

    internal static bool IsPresent(TutorialMechanic condition, LevelConfig puzzle)
    {
        if (condition == TutorialMechanic.Always)
            return true;
        if (puzzle == null)
            return false;

        return condition switch
        {
            TutorialMechanic.NamedNeighbor => puzzle.guests.Any(g => HasPreference(g,
                GuestAdjacencyPreferenceType.WantsNamedGuestNeighbor)),
            TutorialMechanic.FloorPreference => puzzle.guests.Any(g => g.preferredFloorPreferences.Count > 0),
            TutorialMechanic.CleanlinessRequirement => puzzle.guests.Any(g =>
                g.requirements.Contains(GuestRequirement.WantsCleanRoom)),
            TutorialMechanic.ElevatorGuest => puzzle.guests.Any(g =>
                g.preferredTraits.Contains(RoomTrait.NearElevator) || g.requirements.Contains(GuestRequirement.HatesElevatorNoise)),
            TutorialMechanic.ElevatorNoiseRequirement => puzzle.guests.Any(g =>
                g.requirements.Contains(GuestRequirement.HatesElevatorNoise)),
            TutorialMechanic.PartyNoise => HasPair(puzzle, GuestInteractionType.PartyNoise),
            TutorialMechanic.Smoking => HasPair(puzzle, GuestInteractionType.Smoking),
            TutorialMechanic.PetAllergy => HasPair(puzzle, GuestInteractionType.Pets),
            TutorialMechanic.ClosedRoom => puzzle.rooms.Any(r =>
                r.slotType == SlotType.Room && r.availability == RoomAvailability.Closed),
            TutorialMechanic.BrokenElevator => puzzle.rooms.Any(r =>
                r.slotType == SlotType.Elevator && r.elevatorStatus == ElevatorStatus.Broken),
            TutorialMechanic.WorkingElevator => puzzle.rooms.Any(r =>
                r.slotType == SlotType.Elevator && r.elevatorStatus == ElevatorStatus.Working),
            TutorialMechanic.DirtyRoom => puzzle.rooms.Any(r => r.traits.Contains(RoomTrait.Dirty)),
            TutorialMechanic.NearStairs => puzzle.guests.Any(g => g.preferredTraits.Contains(RoomTrait.NearStairs)),
            TutorialMechanic.PetNoise => puzzle.guests.Any(g => g.behaviorTraits.Contains(GuestBehaviorTrait.HasPets)) &&
                puzzle.guests.Any(g => HasPreference(g, GuestAdjacencyPreferenceType.HatesLoudNeighbor)),
            _ => false
        };
    }

    private static bool HasPair(LevelConfig puzzle, GuestInteractionType interaction)
    {
        return PuzzleRules.TryGetRequiredInteraction(interaction, out var behavior, out var preference) &&
            puzzle.guests.Any(actor => actor.behaviorTraits.Contains(behavior) &&
                puzzle.guests.Any(other => other != actor && HasPreference(other, preference)));
    }

    private static bool HasPreference(LevelGuestEntry guest, GuestAdjacencyPreferenceType preference) =>
        guest.adjacencyPreferences.Any(p => p != null && p.type == preference);
}

internal readonly struct ChapterDialogue
{
    internal const string TitleCardId = "campaign.opening-title-card";
    internal readonly string Id;
    internal readonly DialogueSequence Sequence;

    internal ChapterDialogue(string id, DialogueSequence sequence)
    {
        Id = id;
        Sequence = sequence;
    }

    internal bool IsTitleCard => Id == TitleCardId;

    internal static bool IsValidId(string id) =>
        !string.IsNullOrWhiteSpace(id) && id.Trim() == id && id != TitleCardId;
}
