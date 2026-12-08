using System.Collections.Generic;
using UnityEngine;

public static class LevelGenerator
{
    public static List<GeneratedRoomData> GenerateRooms(LevelGeneratorSettings settings)
    {
        List<GeneratedRoomData> slots = new();

        if (settings == null)
            return slots;

        int totalColumnsPerFloor = settings.roomsPerFloor + 1;
        int elevatorColumn = Mathf.Clamp(settings.elevatorColumnIndex, 0, settings.roomsPerFloor);

        if (settings.topFloorFirst)
        {
            for (int floor = settings.floorCount; floor >= 1; floor--)
            {
                GenerateFloor(settings, slots, floor, elevatorColumn, totalColumnsPerFloor);
            }
        }
        else
        {
            for (int floor = 1; floor <= settings.floorCount; floor++)
            {
                GenerateFloor(settings, slots, floor, elevatorColumn, totalColumnsPerFloor);
            }
        }

        ApplyNearElevatorTraits(slots);
        ApplyClosedRooms(settings, slots);

        return slots;
    }

    private static void GenerateFloor(
    LevelGeneratorSettings settings,
    List<GeneratedRoomData> slots,
    int floorNumber,
    int elevatorColumn,
    int totalColumnsPerFloor)
    {
        List<GeneratedRoomData> floorSlots = new();

        for (int column = 0; column < totalColumnsPerFloor; column++)
        {
            if (column == elevatorColumn)
            {
                GeneratedRoomData elevator = new GeneratedRoomData
                {
                    roomNumber = $"E{floorNumber}",
                    slotType = SlotType.Elevator,
                    floorIndex = floorNumber,
                    columnIndex = column,
                    traits = new List<RoomTrait>(),
                    elevatorStatus = settings.elevatorStatus
                };

                floorSlots.Add(elevator);
            }
            else
            {

                GeneratedRoomData room = new GeneratedRoomData
                {
                    roomNumber = "",
                    slotType = SlotType.Room,
                    floorIndex = floorNumber,
                    columnIndex = column,
                    availability = RoomAvailability.Open,
                    traits = GenerateRoomTraits(
    settings,
    floorNumber,
    settings.elevatorStatus == ElevatorStatus.Working &&
    Mathf.Abs(column - elevatorColumn) == 1
)
                };
                floorSlots.Add(room);
            }
        }

        AssignRoomNumbersByElevatorPattern(floorSlots, floorNumber, elevatorColumn);

        for (int i = 0; i < floorSlots.Count; i++)
            slots.Add(floorSlots[i]);
    }


    private static List<RoomTrait> GenerateRoomTraits(
        LevelGeneratorSettings settings,
        int floorNumber,
        bool nearWorkingElevator)
    {
        List<RoomTrait> pool = new();

        if (settings.ruleset == null ||
            settings.ruleset.allowedTraits == null)
            return pool;

        foreach (RoomTrait trait in settings.ruleset.allowedTraits)
        {
            if (trait == RoomTrait.NearElevator)
                continue;

            if (trait == RoomTrait.Balcony && floorNumber < 2)
                continue;

            pool.Add(trait);
        }

        Shuffle(pool);

        int reservedTraits = nearWorkingElevator ? 1 : 0;

        int minRandomTraits = Mathf.Max(
            0,
            settings.minTraitsPerRoom - reservedTraits
        );

        int maxRandomTraits = Mathf.Max(
            0,
            settings.maxTraitsPerRoom - reservedTraits
        );

        int targetCount = Random.Range(
            minRandomTraits,
            maxRandomTraits + 1
        );

        targetCount = Mathf.Clamp(targetCount, 0, pool.Count);

        List<RoomTrait> result = new();

        foreach (RoomTrait candidate in pool)
        {
            if (result.Contains(candidate))
                continue;

            if (RoomTraitRules.ConflictsWithAny(candidate, result))
                continue;

            result.Add(candidate);

            if (result.Count >= targetCount)
                break;
        }

        return result;
    }


    private static void AssignRoomNumbersByElevatorPattern(
     List<GeneratedRoomData> floorSlots,
     int floorNumber,
     int elevatorColumn)
    {
        List<GeneratedRoomData> leftRooms = new();
        List<GeneratedRoomData> rightRooms = new();

        for (int i = 0; i < floorSlots.Count; i++)
        {
            GeneratedRoomData slot = floorSlots[i];

            if (slot.slotType != SlotType.Room)
                continue;

            if (slot.columnIndex < elevatorColumn)
                leftRooms.Add(slot);
            else if (slot.columnIndex > elevatorColumn)
                rightRooms.Add(slot);
        }

        // Left side: closest to elevator gets smallest numbers first.
        // So sort descending by column so the room nearest elevator comes first.
        leftRooms.Sort((a, b) => b.columnIndex.CompareTo(a.columnIndex));

        // Right side: closest to elevator gets smallest numbers first.
        // So sort ascending by column.
        rightRooms.Sort((a, b) => a.columnIndex.CompareTo(b.columnIndex));

        int nextRoomNumber = 1;

        for (int i = 0; i < leftRooms.Count; i++)
        {
            leftRooms[i].roomNumber = $"{floorNumber}{nextRoomNumber:00}";
            nextRoomNumber++;
        }

        for (int i = 0; i < rightRooms.Count; i++)
        {
            rightRooms[i].roomNumber = $"{floorNumber}{nextRoomNumber:00}";
            nextRoomNumber++;
        }
    }

    private static void ApplyNearElevatorTraits(List<GeneratedRoomData> slots)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            GeneratedRoomData slot = slots[i];

            if (slot.slotType != SlotType.Room)
                continue;

            bool nearElevator = false;

            for (int j = 0; j < slots.Count; j++)
            {
                GeneratedRoomData other = slots[j];

                if (other.slotType != SlotType.Elevator)
                    continue;

                if (slot.floorIndex != other.floorIndex)
                    continue;

                if (other.elevatorStatus == ElevatorStatus.Working &&
     Mathf.Abs(slot.columnIndex - other.columnIndex) == 1)
                {
                    nearElevator = true;
                    break;
                }
            }

            if (nearElevator && !slot.traits.Contains(RoomTrait.NearElevator))
                slot.traits.Add(RoomTrait.NearElevator);

            if (!nearElevator && slot.traits.Contains(RoomTrait.NearElevator))
                slot.traits.Remove(RoomTrait.NearElevator);
        }
    }

    public static List<GeneratedGuestData> GenerateGuests(LevelGeneratorSettings settings, List<GeneratedRoomData> slots)
    {
        List<GeneratedGuestData> guests = new();

        if (settings == null || slots == null || slots.Count == 0)
            return guests;

        List<GeneratedRoomData> actualRooms = new();

        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].slotType == SlotType.Room && slots[i].availability == RoomAvailability.Open)
                actualRooms.Add(slots[i]);
        }

        if (actualRooms.Count == 0)
            return guests;

        Shuffle(actualRooms);

        int guestsToGenerate = Mathf.Clamp(settings.guestCount, 1, actualRooms.Count);

        List<string> shuffledNames = new(settings.possibleGuestNames);
        Shuffle(shuffledNames);

        for (int i = 0; i < guestsToGenerate; i++)
        {
            GeneratedRoomData sourceRoom = actualRooms[i];

            GeneratedGuestData guest = new GeneratedGuestData
            {
                guestName = i < shuffledNames.Count ? shuffledNames[i] : $"Guest {i + 1}",
                preferredTraits = GenerateGuestPreferencesFromRoom(settings, sourceRoom),
                preferredFloorPreferences =
                    settings.ruleset != null && settings.ruleset.allowFloorPreferences
                        ? GenerateGuestFloorPreferences(settings, sourceRoom, actualRooms)
                        : new List<FloorPreference>()
            };

            if (settings.ruleset != null)
            {
                ApplyRulesetExtras(settings, guest, guests);
            }

            guests.Add(guest);
        }

        if (!ApplyRequiredGuestInteractions(settings, guests))
            return new List<GeneratedGuestData>();

        RemoveConflictingGuestPreferences(guests);

        return guests;
    }

    private static List<RoomTrait> GenerateGuestPreferencesFromRoom(LevelGeneratorSettings settings, GeneratedRoomData room)
    {
        List<RoomTrait> shuffled = new();

        for (int i = 0; i < room.traits.Count; i++)
        {
            RoomTrait trait = room.traits[i];

            if (!CanBeGuestPreference(trait))
                continue;

            shuffled.Add(trait);
        }

        Shuffle(shuffled);

        int prefCount = Random.Range(settings.minPreferencesPerGuest, settings.maxPreferencesPerGuest + 1);
        prefCount = Mathf.Clamp(prefCount, 1, shuffled.Count);

        List<RoomTrait> prefs = new();

        for (int i = 0; i < shuffled.Count; i++)
        {
            RoomTrait candidate = shuffled[i];

            if (prefs.Contains(candidate))
                continue;

            if (RoomTraitRules.ConflictsWithAny(candidate, prefs))
                continue;

            prefs.Add(candidate);

            if (prefs.Count >= prefCount)
                break;
        }

        return prefs;
    }

    private static List<FloorPreference> GenerateGuestFloorPreferences(
    LevelGeneratorSettings settings,
    GeneratedRoomData sourceRoom,
    List<GeneratedRoomData> allRooms)
    {
        List<FloorPreference> result = new();

        if (sourceRoom == null || allRooms == null || allRooms.Count == 0)
            return result;

        int topFloor = 1;
        for (int i = 0; i < allRooms.Count; i++)
        {
            if (allRooms[i].floorIndex > topFloor)
                topFloor = allRooms[i].floorIndex;
        }

        List<FloorPreference> possible = new();

        if (sourceRoom.floorIndex == 1)
            possible.Add(FloorPreference.FirstFloor);

        if (sourceRoom.floorIndex == 2)
            possible.Add(FloorPreference.SecondFloor);

        if (topFloor >= 3 && sourceRoom.floorIndex == 3)
            possible.Add(FloorPreference.ThirdFloor);

        // Optional: randomly give 0 or 1 floor preferences.
        if (possible.Count > 0 && Random.value < 0.5f)
        {
            int pick = Random.Range(0, possible.Count);
            result.Add(possible[pick]);
        }

        return result;
    }

    private static void ApplyRulesetExtras(
    LevelGeneratorSettings settings,
    GeneratedGuestData guest,
    List<GeneratedGuestData> existingGuests)
    {
        LevelRuleset ruleset = settings.ruleset;
        if (ruleset == null)
            return;

        if (ruleset.allowBehaviorTraits && ruleset.allowedBehaviors != null && ruleset.allowedBehaviors.Count > 0)
        {
            if (Random.value < 0.35f)
            {
                GuestBehaviorTrait behavior = ruleset.allowedBehaviors[Random.Range(0, ruleset.allowedBehaviors.Count)];
                guest.behaviorTraits.Add(behavior);
            }
        }

        if (ruleset.allowRequirements && ruleset.allowedRequirements != null && ruleset.allowedRequirements.Count > 0)
        {
            if (Random.value < 0.35f)
            {
                GuestRequirement requirement = ruleset.allowedRequirements[Random.Range(0, ruleset.allowedRequirements.Count)];
                guest.requirements.Add(requirement);
            }
        }

        if (ruleset.allowAdjacencyRules)
        {
            if (existingGuests.Count > 0 && Random.value < 0.2f)
            {
                GeneratedGuestData target = existingGuests[Random.Range(0, existingGuests.Count)];

                guest.adjacencyPreferences.Add(new GuestAdjacencyPreference
                {
                    type = GuestAdjacencyPreferenceType.WantsNamedGuestNeighbor,
                    targetGuestName = target.guestName
                });
            }
        }
    }

    private static void ApplyClosedRooms(LevelGeneratorSettings settings, List<GeneratedRoomData> slots)
    {
        if (settings == null || slots == null)
            return;

        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].slotType == SlotType.Room)
                slots[i].availability = RoomAvailability.Open;
        }

        if (settings.closedRoomRules == null)
            return;

        for (int r = 0; r < settings.closedRoomRules.Count; r++)
        {
            ClosedRoomRule rule = settings.closedRoomRules[r];

            if (rule == null || rule.closedRoomCount <= 0)
                continue;

            List<GeneratedRoomData> roomsOnFloor = new();

            for (int i = 0; i < slots.Count; i++)
            {
                GeneratedRoomData slot = slots[i];

                if (slot.slotType != SlotType.Room)
                    continue;

                if (slot.floorIndex != rule.floorIndex)
                    continue;

                roomsOnFloor.Add(slot);
            }

            Shuffle(roomsOnFloor);

            int closedCount = Mathf.Clamp(rule.closedRoomCount, 0, roomsOnFloor.Count);

            for (int i = 0; i < closedCount; i++)
            {
                roomsOnFloor[i].availability = RoomAvailability.Closed;

                Debug.Log(
                    $"Closed room {roomsOnFloor[i].roomNumber} " +
                    $"on floor {roomsOnFloor[i].floorIndex}"
                );
            }
        }
    }

    private static bool CanBeGuestPreference(RoomTrait trait)
    {
        switch (trait)
        {
            case RoomTrait.Dirty:
                return false;

            default:
                return true;
        }
    }


    private static bool ApplyRequiredGuestInteractions(
        LevelGeneratorSettings settings,
        List<GeneratedGuestData> guests)
    {
        if (settings.requiredGuestInteractions == null ||
            settings.requiredGuestInteractions.Count == 0)
            return true;

        List<GuestInteractionType> interactions =
            new(settings.requiredGuestInteractions);

        // Prevent duplicate interaction requirements.
        for (int i = interactions.Count - 1; i >= 0; i--)
        {
            if (interactions.IndexOf(interactions[i]) != i)
                interactions.RemoveAt(i);
        }

        // Each interaction uses two distinct guests.
        if (guests.Count < interactions.Count * 2)
            return false;

        List<int> guestIndices = new();

        for (int i = 0; i < guests.Count; i++)
            guestIndices.Add(i);

        Shuffle(guestIndices);

        for (int i = 0; i < interactions.Count; i++)
        {
            GeneratedGuestData behaviorGuest =
                guests[guestIndices[i * 2]];

            GeneratedGuestData sensitiveGuest =
                guests[guestIndices[i * 2 + 1]];

            GuestBehaviorTrait behavior;
            GuestAdjacencyPreferenceType preference;

            switch (interactions[i])
            {
                case GuestInteractionType.PartyNoise:
                    behavior = GuestBehaviorTrait.Parties;
                    preference =
                        GuestAdjacencyPreferenceType.HatesLoudNeighbor;
                    break;

                case GuestInteractionType.Smoking:
                    behavior = GuestBehaviorTrait.Smokes;
                    preference =
                        GuestAdjacencyPreferenceType.HatesSmokingNeighbor;
                    break;

                case GuestInteractionType.Pets:
                    behavior = GuestBehaviorTrait.HasPets;
                    preference =
                        GuestAdjacencyPreferenceType.AllergicToPets;
                    break;

                default:
                    return false;
            }

            // Keep one behavior per guest.
            behaviorGuest.behaviorTraits.Clear();
            behaviorGuest.behaviorTraits.Add(behavior);

            // Prevent guests from disliking their own behavior.
            behaviorGuest.adjacencyPreferences.RemoveAll(
                pref => pref.type == preference
            );

            // Avoid conflicting or redundant adjacency rules.
            sensitiveGuest.adjacencyPreferences.Clear();

            sensitiveGuest.adjacencyPreferences.Add(
                new GuestAdjacencyPreference
                {
                    type = preference
                }
            );
        }

        return true;
    }

    private static void RemoveConflictingGuestPreferences(
    List<GeneratedGuestData> guests)
    {
        foreach (GeneratedGuestData guest in guests)
        {
            if (guest.behaviorTraits.Contains(GuestBehaviorTrait.Parties) ||
    guest.behaviorTraits.Contains(GuestBehaviorTrait.HasPets))
            {
                guest.adjacencyPreferences.RemoveAll(
                    pref => pref.type ==
                        GuestAdjacencyPreferenceType.HatesLoudNeighbor
                );
            }

            if (guest.behaviorTraits.Contains(GuestBehaviorTrait.Smokes))
            {
                guest.adjacencyPreferences.RemoveAll(
                    pref => pref.type ==
                        GuestAdjacencyPreferenceType.HatesSmokingNeighbor
                );
            }

            if (guest.behaviorTraits.Contains(GuestBehaviorTrait.HasPets))
            {
                guest.adjacencyPreferences.RemoveAll(
                    pref => pref.type ==
                        GuestAdjacencyPreferenceType.AllergicToPets
                );
            }
        }
    }


    private static void Shuffle<T>(List<T> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            int j = Random.Range(i, list.Count);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}