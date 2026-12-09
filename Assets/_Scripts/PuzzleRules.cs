using System;
using System.Collections.Generic;
using System.Linq;

internal enum NeighborConflict
{
    None,
    Horizontal,
    Noise
}

internal static class PuzzleRules
{
    // The input includes every guest room on the floor, including closed rooms.
    internal static (T Left, T Right) StairEdges<T>(IEnumerable<T> floorRooms, Func<T, int> column)
        where T : class
    {
        T left = null;
        T right = null;
        foreach (T room in floorRooms)
        {
            if (left == null || column(room) < column(left))
                left = room;
            if (right == null || column(room) > column(right))
                right = room;
        }
        return (left, right);
    }

    internal static bool RoomMatchesGuest(GeneratedRoomData room, GeneratedGuestData guest) =>
        RoomMatchesGuest(room.traits, room.floorIndex, guest.preferredTraits,
            guest.preferredFloorPreferences, guest.requirements);

    internal static bool RoomMatchesGuest(
        IReadOnlyList<RoomTrait> traits, int floor, IReadOnlyList<RoomTrait> preferences,
        IReadOnlyList<FloorPreference> floors, IReadOnlyList<GuestRequirement> requirements)
    {
        for (int i = 0; i < preferences.Count; i++)
            if (!traits.Contains(preferences[i]))
                return false;

        for (int i = 0; i < floors.Count; i++)
            if (!MatchesFloor(floor, floors[i]))
                return false;

        for (int i = 0; i < requirements.Count; i++)
            if (!RoomMatchesRequirement(traits, requirements[i]))
                return false;

        return true;
    }

    internal static bool MatchesFloor(int floor, FloorPreference preference) =>
        preference switch
        {
            FloorPreference.FirstFloor => floor == 1,
            FloorPreference.SecondFloor => floor == 2,
            FloorPreference.ThirdFloor => floor == 3,
            _ => false
        };

    internal static bool RoomMatchesRequirement(IReadOnlyList<RoomTrait> traits, GuestRequirement requirement) =>
        requirement switch
        {
            GuestRequirement.WantsCleanRoom => !traits.Contains(RoomTrait.Dirty),
            GuestRequirement.HatesElevatorNoise => !traits.Contains(RoomTrait.NearElevator),
            _ => true
        };

    internal static NeighborConflict GetNeighborConflict(
        GuestAdjacencyPreferenceType preference, IReadOnlyList<GuestBehaviorTrait> behaviors) =>
        preference switch
        {
            GuestAdjacencyPreferenceType.HatesSmokingNeighbor when behaviors.Contains(GuestBehaviorTrait.Smokes)
                => NeighborConflict.Horizontal,
            GuestAdjacencyPreferenceType.AllergicToPets when behaviors.Contains(GuestBehaviorTrait.HasPets)
                => NeighborConflict.Horizontal,
            GuestAdjacencyPreferenceType.HatesLoudNeighbor when behaviors.Contains(GuestBehaviorTrait.Parties) ||
                behaviors.Contains(GuestBehaviorTrait.HasPets) => NeighborConflict.Noise,
            _ => NeighborConflict.None
        };

    internal static bool AreAdjacent(int floor, int column, int otherFloor, int otherColumn) =>
        floor == otherFloor && Math.Abs(column - otherColumn) == 1;

    internal static bool AreAdjacent(GeneratedRoomData a, GeneratedRoomData b) =>
        AreAdjacent(a.floorIndex, a.columnIndex, b.floorIndex, b.columnIndex);

    internal static bool AreNoiseAdjacent(int floor, int column, int otherFloor, int otherColumn) =>
        AreAdjacent(floor, column, otherFloor, otherColumn) ||
        (column == otherColumn && Math.Abs(floor - otherFloor) == 1);

    internal static bool IsConflictAdjacent(
        NeighborConflict conflict, int floor, int column, int otherFloor, int otherColumn) =>
        conflict switch
        {
            NeighborConflict.Horizontal => AreAdjacent(floor, column, otherFloor, otherColumn),
            NeighborConflict.Noise => AreNoiseAdjacent(floor, column, otherFloor, otherColumn),
            _ => false
        };

    internal static bool HasNeighborConflict(
        GuestAdjacencyPreferenceType preference, GeneratedGuestData neighbor,
        GeneratedRoomData room, GeneratedRoomData neighborRoom) =>
        IsConflictAdjacent(GetNeighborConflict(preference, neighbor.behaviorTraits),
            room.floorIndex, room.columnIndex, neighborRoom.floorIndex, neighborRoom.columnIndex);

    internal static bool MatchesNeighborName(string targetName, string neighborName) =>
        !string.IsNullOrWhiteSpace(targetName) && neighborName == targetName;

    internal static bool TryGetRequiredInteraction(
        GuestInteractionType interaction, out GuestBehaviorTrait behavior, out GuestAdjacencyPreferenceType preference)
    {
        switch (interaction)
        {
            case GuestInteractionType.PartyNoise:
                behavior = GuestBehaviorTrait.Parties;
                preference = GuestAdjacencyPreferenceType.HatesLoudNeighbor;
                return true;
            case GuestInteractionType.Smoking:
                behavior = GuestBehaviorTrait.Smokes;
                preference = GuestAdjacencyPreferenceType.HatesSmokingNeighbor;
                return true;
            case GuestInteractionType.Pets:
                behavior = GuestBehaviorTrait.HasPets;
                preference = GuestAdjacencyPreferenceType.AllergicToPets;
                return true;
            default:
                behavior = default;
                preference = default;
                return false;
        }
    }
}
