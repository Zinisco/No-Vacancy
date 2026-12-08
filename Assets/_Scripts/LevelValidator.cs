using System.Collections.Generic;
using UnityEngine;

public static class LevelValidator
{
    public static bool CanSolve(List<GeneratedRoomData> slots, List<GeneratedGuestData> guests)
    {
        return slots != null && BuildCandidateRooms(GetRoomSlots(slots), guests) != null;
    }

    public static bool HasUniqueSolution(List<GeneratedRoomData> slots, List<GeneratedGuestData> guests)
    {
        return CountSolutions(slots, guests, 2) == 1;
    }

    public static bool HasSolution(List<GeneratedRoomData> slots, List<GeneratedGuestData> guests)
    {
        return CountSolutions(slots, guests, 1) == 1;
    }

    public static bool IsInterestingPuzzle(
        List<GeneratedRoomData> slots, List<GeneratedGuestData> guests, float ambiguityThreshold = 0.5f)
    {
        return CountSolutions(slots, guests, 1, ambiguityThreshold) == 1;
    }

    public static int CountMatchingRoomsForGuest(List<GeneratedRoomData> slots, GeneratedGuestData guest)
    {
        if (slots == null || guest == null)
            return 0;

        List<GeneratedRoomData> rooms = GetRoomSlots(slots);
        return GetCompatibleRoomIndices(rooms, guest, GetTopFloorIndex(rooms)).Count;
    }

    private static List<int> GetCompatibleRoomIndices(
        List<GeneratedRoomData> rooms, GeneratedGuestData guest, int topFloor)
    {
        var candidates = new List<int>();
        for (int roomIndex = 0; roomIndex < rooms.Count; roomIndex++)
        {
            if (RoomMatchesGuest(rooms[roomIndex], guest, topFloor))
                candidates.Add(roomIndex);
        }

        return candidates;
    }

    private static List<int>[] BuildCandidateRooms(
        List<GeneratedRoomData> rooms, List<GeneratedGuestData> guests)
    {
        if (guests == null || guests.Count == 0 || guests.Count > rooms.Count)
            return null;

        foreach (GeneratedRoomData room in rooms)
        {
            if (RoomTraitRules.HasAnyConflict(room.traits))
                return null;
        }

        int topFloor = GetTopFloorIndex(rooms);
        var candidates = new List<int>[guests.Count];
        for (int guestIndex = 0; guestIndex < guests.Count; guestIndex++)
        {
            GeneratedGuestData guest = guests[guestIndex];
            if (guest == null || RoomTraitRules.HasAnyConflict(guest.preferredTraits))
                return null;

            candidates[guestIndex] = GetCompatibleRoomIndices(rooms, guest, topFloor);
            if (candidates[guestIndex].Count == 0)
                return null;
        }

        return candidates;
    }

    private enum NeighborConflict
    {
        None = 0,
        Horizontal = 1,
        Noise = 2
    }

    private static int CountSolutions(
        List<GeneratedRoomData> slots, List<GeneratedGuestData> guests, int stopAfter,
        float ambiguityThreshold = 0)
    {
        if (slots == null)
            return 0;

        List<GeneratedRoomData> rooms = GetRoomSlots(slots);
        List<int>[] candidates = BuildCandidateRooms(rooms, guests);
        if (candidates == null)
            return 0;

        var order = new List<int>(guests.Count);
        int ambiguous = 0;
        for (int i = 0; i < guests.Count; i++)
        {
            order.Add(i);
            if (candidates[i].Count > 1)
                ambiguous++;
        }

        if (ambiguous < Mathf.CeilToInt(guests.Count * ambiguityThreshold))
            return 0;

        order.Sort((a, b) => candidates[a].Count.CompareTo(candidates[b].Count));

        var conflicts = new List<(int guest, NeighborConflict type)>[guests.Count];
        var namedPreferences = new List<(int guest, string name)>();
        for (int i = 0; i < guests.Count; i++)
        {
            foreach (GuestAdjacencyPreference preference in guests[i].adjacencyPreferences)
            {
                if (preference.type == GuestAdjacencyPreferenceType.WantsNamedGuestNeighbor)
                {
                    namedPreferences.Add((i, preference.targetGuestName));
                    continue;
                }

                for (int j = 0; j < guests.Count; j++)
                {
                    if (i == j)
                        continue;

                    NeighborConflict type = GetNeighborConflict(preference.type, guests[j]);
                    if (type == NeighborConflict.None)
                        continue;

                    (conflicts[i] ??= new()).Add((j, type));
                    (conflicts[j] ??= new()).Add((i, type));
                }
            }
        }

        var usedRooms = new bool[rooms.Count];
        var assignments = new int[guests.Count];
        System.Array.Fill(assignments, -1);
        int solutions = 0;
        Search(0);
        return solutions;

        void Search(int depth)
        {
            if (depth == order.Count)
            {
                foreach (var preference in namedPreferences)
                {
                    if (!HasNamedNeighbor(preference.guest, preference.name, rooms, guests, assignments))
                        return;
                }

                solutions++;
                return;
            }

            int guest = order[depth];
            foreach (int room in candidates[guest])
            {
                if (usedRooms[room])
                    continue;

                if (conflicts[guest] != null && HasConflict(rooms[room], conflicts[guest]))
                    continue;

                usedRooms[room] = true;
                assignments[guest] = room;
                Search(depth + 1);
                assignments[guest] = -1;
                usedRooms[room] = false;
                if (solutions >= stopAfter)
                    return;
            }
        }

        bool HasConflict(GeneratedRoomData room, List<(int guest, NeighborConflict type)> neighbors)
        {
            foreach (var neighbor in neighbors)
            {
                int otherRoom = assignments[neighbor.guest];
                if (otherRoom < 0)
                    continue;

                bool adjacent = neighbor.type == NeighborConflict.Noise
                    ? AreRoomsNoiseAdjacent(room, rooms[otherRoom])
                    : AreRoomsAdjacent(room, rooms[otherRoom]);
                if (adjacent)
                    return true;
            }

            return false;
        }
    }

    private static NeighborConflict GetNeighborConflict(
        GuestAdjacencyPreferenceType preference, GeneratedGuestData neighbor)
    {
        switch (preference)
        {
            case GuestAdjacencyPreferenceType.HatesSmokingNeighbor:
                if (neighbor.behaviorTraits.Contains(GuestBehaviorTrait.Smokes))
                    return NeighborConflict.Horizontal;
                break;
            case GuestAdjacencyPreferenceType.AllergicToPets:
                if (neighbor.behaviorTraits.Contains(GuestBehaviorTrait.HasPets))
                    return NeighborConflict.Horizontal;
                break;
            case GuestAdjacencyPreferenceType.HatesLoudNeighbor:
                if (neighbor.behaviorTraits.Contains(GuestBehaviorTrait.Parties) ||
                    neighbor.behaviorTraits.Contains(GuestBehaviorTrait.HasPets))
                    return NeighborConflict.Noise;
                break;
        }

        return NeighborConflict.None;
    }

    private static List<GeneratedRoomData> GetRoomSlots(List<GeneratedRoomData> slots)
    {
        List<GeneratedRoomData> rooms = new();

        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].slotType == SlotType.Room &&
                slots[i].availability == RoomAvailability.Open)
            {
                rooms.Add(slots[i]);
            }
        }

        return rooms;
    }

    internal static bool RoomMatchesGuest(GeneratedRoomData room, GeneratedGuestData guest, int topFloor)
    {
        for (int i = 0; i < guest.preferredTraits.Count; i++)
        {
            if (!room.traits.Contains(guest.preferredTraits[i]))
                return false;
        }

        for (int i = 0; i < guest.preferredFloorPreferences.Count; i++)
        {
            if (!RoomMatchesFloorPreference(room, guest.preferredFloorPreferences[i], topFloor))
                return false;
        }

        for (int i = 0; i < guest.requirements.Count; i++)
        {
            if (!RoomMatchesRequirement(room, guest.requirements[i]))
                return false;
        }

        return true;
    }

    internal static bool RoomMatchesRequirement(GeneratedRoomData room, GuestRequirement requirement)
    {
        return requirement switch
        {
            GuestRequirement.WantsCleanRoom => !room.traits.Contains(RoomTrait.Dirty),
            GuestRequirement.HatesElevatorNoise => !room.traits.Contains(RoomTrait.NearElevator),
            _ => true
        };
    }

    internal static bool BehaviorConflictsWithPreference(GuestAdjacencyPreferenceType preference, GeneratedGuestData guest)
    {
        return GetNeighborConflict(preference, guest) != NeighborConflict.None;
    }

    internal static bool HasNeighborConflict(
        GuestAdjacencyPreferenceType preference, GeneratedGuestData neighbor,
        GeneratedRoomData room, GeneratedRoomData neighborRoom)
    {
        return GetNeighborConflict(preference, neighbor) switch
        {
            NeighborConflict.Horizontal => AreRoomsAdjacent(room, neighborRoom),
            NeighborConflict.Noise => AreRoomsNoiseAdjacent(room, neighborRoom),
            _ => false
        };
    }

    private static bool RoomMatchesFloorPreference(GeneratedRoomData room, FloorPreference preference, int topFloor)
    {
        switch (preference)
        {
            case FloorPreference.FirstFloor:
                return room.floorIndex == 1;

            case FloorPreference.SecondFloor:
                return room.floorIndex == 2;

            case FloorPreference.ThirdFloor:
                return room.floorIndex == topFloor;

            default:
                return false;
        }
    }

    private static bool HasNamedNeighbor(
        int guest, string targetName, List<GeneratedRoomData> rooms,
        List<GeneratedGuestData> guests, int[] assignments)
    {
        if (string.IsNullOrWhiteSpace(targetName))
            return false;

        for (int i = 0; i < guests.Count; i++)
        {
            if (i != guest && guests[i].guestName == targetName &&
                AreRoomsAdjacent(rooms[assignments[guest]], rooms[assignments[i]]))
                return true;
        }

        return false;
    }

    internal static bool AreRoomsAdjacent(GeneratedRoomData a, GeneratedRoomData b)
    {
        if (a.floorIndex != b.floorIndex)
            return false;

        return Mathf.Abs(a.columnIndex - b.columnIndex) == 1;
    }

    private static bool AreRoomsNoiseAdjacent(GeneratedRoomData a, GeneratedRoomData b)
    {
        int floorDifference = Mathf.Abs(a.floorIndex - b.floorIndex);
        int columnDifference = Mathf.Abs(a.columnIndex - b.columnIndex);

        bool horizontalNeighbor = floorDifference == 0 && columnDifference == 1;
        bool verticalNeighbor = floorDifference == 1 && columnDifference == 0;

        return horizontalNeighbor || verticalNeighbor;
    }


    internal static int GetTopFloorIndex(List<GeneratedRoomData> rooms)
    {
        int topFloor = 1;

        for (int i = 0; i < rooms.Count; i++)
        {
            if (rooms[i].floorIndex > topFloor)
                topFloor = rooms[i].floorIndex;
        }

        return topFloor;
    }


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

    public static bool HasMeaningfulRequiredInteractions(
        List<GeneratedRoomData> slots,
        List<GeneratedGuestData> guests,
        List<GuestInteractionType> requiredInteractions)
    {
        if (requiredInteractions == null ||
            requiredInteractions.Count == 0)
            return true;

        List<GeneratedRoomData> rooms = GetRoomSlots(slots);
        int topFloor = GetTopFloorIndex(rooms);

        foreach (GuestInteractionType interaction in requiredInteractions)
        {
            if (!TryGetRequiredInteraction(interaction, out var behavior, out var preference))
                return false;

            bool meaningful = false;

            for (int a = 0; a < guests.Count && !meaningful; a++)
            {
                if (!guests[a].behaviorTraits.Contains(behavior))
                    continue;

                for (int b = 0; b < guests.Count && !meaningful; b++)
                {
                    if (a == b)
                        continue;

                    bool hasPreference = false;

                    foreach (GuestAdjacencyPreference pref
                             in guests[b].adjacencyPreferences)
                    {
                        if (pref.type == preference)
                        {
                            hasPreference = true;
                            break;
                        }
                    }

                    if (!hasPreference)
                        continue;

                    foreach (GeneratedRoomData roomA in rooms)
                    {
                        if (!RoomMatchesGuest(
                            roomA, guests[a], topFloor))
                            continue;

                        foreach (GeneratedRoomData roomB in rooms)
                        {
                            if (roomA == roomB ||
                                !RoomMatchesGuest(
                                    roomB, guests[b], topFloor))
                                continue;

                            if (HasNeighborConflict(preference, guests[a], roomB, roomA))
                            {
                                meaningful = true;
                                break;
                            }
                        }

                        if (meaningful)
                            break;
                    }
                }
            }

            if (!meaningful)
                return false;
        }

        return true;
    }

}