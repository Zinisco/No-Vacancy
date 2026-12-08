using System.Collections.Generic;
using UnityEngine;

public static class LevelValidator
{
    public static bool CanSolve(List<GeneratedRoomData> slots, List<GeneratedGuestData> guests)
    {
        if (slots == null || guests == null)
            return false;

        List<GeneratedRoomData> rooms = GetRoomSlots(slots);

        if (guests.Count > rooms.Count)
            return false;

        int topFloor = GetTopFloorIndex(rooms);

        for (int i = 0; i < rooms.Count; i++)
        {
            if (RoomTraitRules.HasAnyConflict(rooms[i].traits))
                return false;
        }

        for (int i = 0; i < guests.Count; i++)
        {
            if (RoomTraitRules.HasAnyConflict(guests[i].preferredTraits))
                return false;
        }

        for (int i = 0; i < guests.Count; i++)
        {
            if (CountMatchingRoomsForGuest(rooms, guests[i], topFloor) == 0)
                return false;
        }

        return true;
    }

    public static bool HasUniqueSolution(List<GeneratedRoomData> slots, List<GeneratedGuestData> guests)
    {
        if (!CanSolve(slots, guests))
            return false;

        List<GeneratedRoomData> rooms = GetRoomSlots(slots);
        int solutionCount = CountSolutions(rooms, guests, 2);
        return solutionCount == 1;
    }

    public static bool HasSolution(
    List<GeneratedRoomData> slots,
    List<GeneratedGuestData> guests)
    {
        if (!CanSolve(slots, guests))
            return false;

        List<GeneratedRoomData> rooms = GetRoomSlots(slots);

        return CountSolutions(rooms, guests, 1) > 0;
    }

    public static bool IsInterestingPuzzle(List<GeneratedRoomData> slots, List<GeneratedGuestData> guests, float ambiguityThreshold = 0.5f)
    {
        if (!CanSolve(slots, guests))
            return false;

        List<GeneratedRoomData> rooms = GetRoomSlots(slots);
        int topFloor = GetTopFloorIndex(rooms);

        int ambiguousGuests = 0;

       for (int i = 0; i < guests.Count; i++)
        {
            int matches = CountMatchingRoomsForGuest(rooms, guests[i], topFloor);

            if (matches == 0)
                return false;

            if (matches >= 2)
                ambiguousGuests++;
        }

        int requiredAmbiguous = Mathf.CeilToInt(guests.Count * ambiguityThreshold);
        if (ambiguousGuests < requiredAmbiguous)
            return false;

        int solutionCount = CountSolutions(rooms, guests, 2);
        return CountSolutions(rooms, guests, 1) > 0;
    }

    public static int CountMatchingRoomsForGuest(List<GeneratedRoomData> slots, GeneratedGuestData guest)
    {
        if (slots == null || guest == null)
            return 0;

        int topFloor = GetTopFloorIndex(slots);
        return CountMatchingRoomsForGuest(slots, guest, topFloor);
    }

    private static int CountMatchingRoomsForGuest(List<GeneratedRoomData> slots, GeneratedGuestData guest, int topFloor)
    {
        if (slots == null || guest == null)
            return 0;

        int count = 0;

        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].slotType != SlotType.Room)
                continue;

            if (RoomMatchesGuest(slots[i], guest, topFloor))
                count++;
        }

        return count;
    }

    private static int CountSolutions(List<GeneratedRoomData> rooms, List<GeneratedGuestData> guests, int stopAfter)
    {
        bool[] usedRooms = new bool[rooms.Count];
        int[] guestToRoom = new int[guests.Count];

        for (int i = 0; i < guestToRoom.Length; i++)
            guestToRoom[i] = -1;

        int topFloor = GetTopFloorIndex(rooms);
        List<int> guestOrder = BuildMostConstrainedGuestOrder(rooms, guests, topFloor);

        return CountSolutionsRecursive(
            rooms,
            guests,
            guestOrder,
            0,
            usedRooms,
            guestToRoom,
            stopAfter,
            topFloor
        );
    }

    private static int CountSolutionsRecursive(
    List<GeneratedRoomData> rooms,
    List<GeneratedGuestData> guests,
    List<int> guestOrder,
    int guestDepth,
    bool[] usedRooms,
    int[] guestToRoom,
    int stopAfter,
    int topFloor)
    {
        if (guestDepth >= guestOrder.Count)
        {
            return FullArrangementIsValid(rooms, guests, guestToRoom) ? 1 : 0;
        }

        int guestIndex = guestOrder[guestDepth];
        GeneratedGuestData guest = guests[guestIndex];

        int totalSolutions = 0;

        for (int roomIndex = 0; roomIndex < rooms.Count; roomIndex++)
        {
            if (usedRooms[roomIndex])
                continue;

            if (!RoomMatchesGuest(rooms[roomIndex], guest, topFloor))
                continue;

            usedRooms[roomIndex] = true;

            guestToRoom[guestIndex] = roomIndex;

            totalSolutions += CountSolutionsRecursive(
                rooms,
                guests,
                guestOrder,
                guestDepth + 1,
                usedRooms,
                guestToRoom,
                stopAfter,
                topFloor
            );

            guestToRoom[guestIndex] = -1;

            usedRooms[roomIndex] = false;

            if (totalSolutions >= stopAfter)
                return totalSolutions;
        }

        return totalSolutions;
    }

    private static List<int> BuildMostConstrainedGuestOrder(List<GeneratedRoomData> rooms, List<GeneratedGuestData> guests, int topFloor)
    {
        List<int> indices = new List<int>();

        for (int i = 0; i < guests.Count; i++)
            indices.Add(i);

        indices.Sort((a, b) =>
        {
            int countA = CountMatchingRoomsForGuest(rooms, guests[a], topFloor);
            int countB = CountMatchingRoomsForGuest(rooms, guests[b], topFloor);

            return countA.CompareTo(countB);
        });

        return indices;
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

    private static bool RoomMatchesGuest(GeneratedRoomData room, GeneratedGuestData guest, int topFloor)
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
            switch (guest.requirements[i])
            {
                case GuestRequirement.WantsCleanRoom:
                    if (room.traits.Contains(RoomTrait.Dirty))
                        return false;
                    break;

                case GuestRequirement.HatesElevatorNoise:
                    if (room.traits.Contains(RoomTrait.NearElevator))
                        return false;
                    break;
            }
        }

        return true;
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

    private static bool FullArrangementIsValid(
    List<GeneratedRoomData> rooms,
    List<GeneratedGuestData> guests,
    int[] guestToRoom)
    {
        for (int guestIndex = 0; guestIndex < guests.Count; guestIndex++)
        {
            GeneratedGuestData guest = guests[guestIndex];
            GeneratedRoomData room = rooms[guestToRoom[guestIndex]];

            foreach (GuestAdjacencyPreference pref in guest.adjacencyPreferences)
            {
                if (!AdjacencyPreferenceSatisfied(pref, guestIndex, room, rooms, guests, guestToRoom))
                    return false;
            }
        }

        return true;
    }

    private static bool AdjacencyPreferenceSatisfied(
       GuestAdjacencyPreference pref,
       int guestIndex,
       GeneratedRoomData guestRoom,
       List<GeneratedRoomData> rooms,
       List<GeneratedGuestData> guests,
       int[] guestToRoom)
    {
        bool foundNamedNeighbor = false;

        for (int i = 0; i < guests.Count; i++)
        {
            if (i == guestIndex)
                continue;

            GeneratedGuestData otherGuest = guests[i];
            GeneratedRoomData otherRoom = rooms[guestToRoom[i]];

            bool adjacent = AreRoomsAdjacent(guestRoom, otherRoom);
            bool noiseAdjacent = AreRoomsNoiseAdjacent(guestRoom, otherRoom);

            switch (pref.type)
            {
                case GuestAdjacencyPreferenceType.HatesSmokingNeighbor:
                    if (adjacent &&
                        otherGuest.behaviorTraits.Contains(GuestBehaviorTrait.Smokes))
                        return false;
                    break;

                case GuestAdjacencyPreferenceType.HatesLoudNeighbor:
                    if (noiseAdjacent &&
                        (otherGuest.behaviorTraits.Contains(GuestBehaviorTrait.Parties) ||
                         otherGuest.behaviorTraits.Contains(GuestBehaviorTrait.HasPets)))
                    {
                        return false;
                    }
                    break;

                case GuestAdjacencyPreferenceType.WantsNamedGuestNeighbor:
                    if (adjacent &&
                        otherGuest.guestName == pref.targetGuestName)
                        foundNamedNeighbor = true;
                    break;
                case GuestAdjacencyPreferenceType.AllergicToPets:
                    if (adjacent &&
                        otherGuest.behaviorTraits.Contains(
                            GuestBehaviorTrait.HasPets))
                        return false;
                    break;
            }
        }

        if (pref.type == GuestAdjacencyPreferenceType.WantsNamedGuestNeighbor)
            return foundNamedNeighbor;

        return true;
    }

    private static bool AreRoomsAdjacent(GeneratedRoomData a, GeneratedRoomData b)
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


    private static int GetTopFloorIndex(List<GeneratedRoomData> rooms)
    {
        int topFloor = 1;

        for (int i = 0; i < rooms.Count; i++)
        {
            if (rooms[i].floorIndex > topFloor)
                topFloor = rooms[i].floorIndex;
        }

        return topFloor;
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
            GuestBehaviorTrait behavior;
            GuestAdjacencyPreferenceType preference;
            bool usesNoiseAdjacency;

            switch (interaction)
            {
                case GuestInteractionType.PartyNoise:
                    behavior = GuestBehaviorTrait.Parties;
                    preference =
                        GuestAdjacencyPreferenceType.HatesLoudNeighbor;
                    usesNoiseAdjacency = true;
                    break;

                case GuestInteractionType.Smoking:
                    behavior = GuestBehaviorTrait.Smokes;
                    preference =
                        GuestAdjacencyPreferenceType.HatesSmokingNeighbor;
                    usesNoiseAdjacency = false;
                    break;

                case GuestInteractionType.Pets:
                    behavior = GuestBehaviorTrait.HasPets;
                    preference =
                        GuestAdjacencyPreferenceType.AllergicToPets;
                    usesNoiseAdjacency = false;
                    break;

                default:
                    return false;
            }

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

                            bool adjacent = usesNoiseAdjacency
                                ? AreRoomsNoiseAdjacent(roomA, roomB)
                                : AreRoomsAdjacent(roomA, roomB);

                            if (adjacent)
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