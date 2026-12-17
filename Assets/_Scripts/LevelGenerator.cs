using System.Collections.Generic;
using System.Linq;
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
        var edges = PuzzleRules.StairEdges(floorSlots.Where(slot => slot.slotType == SlotType.Room),
            room => room.columnIndex);
        edges.Left?.traits.Add(RoomTrait.NearStairs);
        if (edges.Right != edges.Left)
            edges.Right?.traits.Add(RoomTrait.NearStairs);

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
            if (trait is RoomTrait.NearElevator or RoomTrait.NearStairs)
                continue;

            if (floorNumber < 2 && (trait == RoomTrait.Balcony ||
                (!settings.legacyGeneration && trait == RoomTrait.ScenicView)))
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

        bool canRequestStairs = settings.ruleset?.allowedTraits?.Contains(RoomTrait.NearStairs) == true;
        bool IsEligible(RoomTrait trait) => trait != RoomTrait.Dirty &&
            (trait != RoomTrait.NearStairs || canRequestStairs);

        var sourceRooms = actualRooms.FindAll(room =>
            room.traits.FindAll(IsEligible).Count >= settings.minPreferencesPerGuest);
        if (settings.guestCount <= 0 || settings.guestCount > sourceRooms.Count)
            return guests;

        Shuffle(sourceRooms);
        int guestsToGenerate = settings.guestCount;

        List<string> shuffledNames = new(settings.possibleGuestNames);
        Shuffle(shuffledNames);

        for (int i = 0; i < guestsToGenerate; i++)
        {
            GeneratedRoomData sourceRoom = sourceRooms[i];

            GeneratedGuestData guest = new GeneratedGuestData
            {
                guestName = i < shuffledNames.Count ? shuffledNames[i] : $"Guest {i + 1}",
                preferredFloorPreferences =
                    settings.ruleset != null && settings.ruleset.allowFloorPreferences
                        ? GenerateGuestFloorPreferences(sourceRoom)
                        : new List<FloorPreference>()
            };

            if (settings.ruleset != null)
                ApplyRulesetExtras(settings, guest, guests, sourceRooms, i);

            guest.preferredTraits = GenerateGuestPreferencesFromRoom(settings, sourceRoom, actualRooms, guest, IsEligible);
            // Guard the final combination independently of assignment order.
            if (!settings.legacyGeneration && guest.preferredTraits.Contains(RoomTrait.NearStairs) &&
                guest.requirements.Contains(GuestRequirement.HatesElevatorNoise))
                return new List<GeneratedGuestData>();
            guests.Add(guest);
        }

        if (!ApplyRequiredGuestInteractions(settings, guests, sourceRooms))
            return new List<GeneratedGuestData>();

        RemoveConflictingGuestPreferences(guests);

        return guests;
    }

    private static List<RoomTrait> GenerateGuestPreferencesFromRoom(
        LevelGeneratorSettings settings, GeneratedRoomData sourceRoom, List<GeneratedRoomData> rooms,
        GeneratedGuestData guest, System.Predicate<RoomTrait> isEligible)
    {
        List<RoomTrait> eligible = sourceRoom.traits.FindAll(isEligible);
        if (!settings.legacyGeneration && guest.requirements.Contains(GuestRequirement.HatesElevatorNoise))
            eligible.Remove(RoomTrait.NearStairs);
        int maxCount = Mathf.Min(settings.maxPreferencesPerGuest, eligible.Count);
        int count = Random.Range(settings.minPreferencesPerGuest, maxCount + 1);
        Shuffle(eligible);
        List<RoomTrait> preferences = eligible.GetRange(0, count);

        // Keep the sampled preference count. If this combination is unique to the source
        // room, look for another combination of the same size that creates a room choice.
        guest.preferredTraits = preferences;
        foreach (GeneratedRoomData room in rooms)
        {
            if (room != sourceRoom && PuzzleRules.RoomMatchesGuest(room, guest))
                return preferences;
        }

        guest.preferredTraits = new List<RoomTrait>();
        var sharedOptions = new List<List<RoomTrait>>();
        foreach (GeneratedRoomData room in rooms)
        {
            if (room == sourceRoom || !PuzzleRules.RoomMatchesGuest(room, guest))
                continue;

            List<RoomTrait> shared = eligible.FindAll(room.traits.Contains);
            if (shared.Count >= count)
                sharedOptions.Add(shared);
        }

        if (sharedOptions.Count == 0)
            return preferences;

        List<RoomTrait> chosen = sharedOptions[Random.Range(0, sharedOptions.Count)];
        return chosen.GetRange(0, count);
    }

    private static List<FloorPreference> GenerateGuestFloorPreferences(GeneratedRoomData sourceRoom)
    {
        List<FloorPreference> result = new();
        List<FloorPreference> possible = new();

        if (sourceRoom.floorIndex == 1)
            possible.Add(FloorPreference.FirstFloor);

        if (sourceRoom.floorIndex == 2)
            possible.Add(FloorPreference.SecondFloor);

        if (PuzzleRules.MatchesFloor(sourceRoom.floorIndex, FloorPreference.ThirdFloor))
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
        LevelGeneratorSettings settings, GeneratedGuestData guest,
        List<GeneratedGuestData> existingGuests, List<GeneratedRoomData> sourceRooms, int guestIndex)
    {
        LevelRuleset ruleset = settings.ruleset;
        GeneratedRoomData sourceRoom = sourceRooms[guestIndex];

        if (ruleset.allowBehaviorTraits && ruleset.allowedBehaviors != null &&
            ruleset.allowedBehaviors.Count > 0 && Random.value < 0.35f)
        {
            guest.behaviorTraits.Add(ruleset.allowedBehaviors[Random.Range(0, ruleset.allowedBehaviors.Count)]);
        }

        if (ruleset.allowRequirements && ruleset.allowedRequirements != null && Random.value < 0.35f)
        {
            var compatible = ruleset.allowedRequirements.FindAll(
                requirement => PuzzleRules.RoomMatchesRequirement(sourceRoom.traits, requirement));
            if (!settings.legacyGeneration && sourceRoom.traits.Contains(RoomTrait.NearStairs) &&
                sourceRoom.traits.Count(t => t != RoomTrait.Dirty && t != RoomTrait.NearStairs) < settings.minPreferencesPerGuest)
                compatible.RemoveAll(r => r == GuestRequirement.HatesElevatorNoise);
            if (compatible.Count > 0)
                guest.requirements.Add(compatible[Random.Range(0, compatible.Count)]);
        }

        if (ruleset.allowAdjacencyRules && existingGuests.Count > 0 && Random.value < 0.2f)
        {
            var neighbors = new List<int>();
            for (int i = 0; i < existingGuests.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(existingGuests[i].guestName) &&
                    PuzzleRules.AreAdjacent(sourceRoom, sourceRooms[i]))
                    neighbors.Add(i);
            }

            if (neighbors.Count > 0)
            {
                guest.adjacencyPreferences.Add(new GuestAdjacencyPreference
                {
                    type = GuestAdjacencyPreferenceType.WantsNamedGuestNeighbor,
                    targetGuestName = existingGuests[neighbors[Random.Range(0, neighbors.Count)]].guestName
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

    private static bool ApplyRequiredGuestInteractions(
        LevelGeneratorSettings settings, List<GeneratedGuestData> guests, List<GeneratedRoomData> sourceRooms)
    {
        if (settings.requiredGuestInteractions == null || settings.requiredGuestInteractions.Count == 0)
            return true;

        var availableGuests = new List<int>();
        for (int i = 0; i < guests.Count; i++)
            availableGuests.Add(i);
        Shuffle(availableGuests);

        var assigned = new HashSet<GuestInteractionType>();
        foreach (GuestInteractionType interaction in settings.requiredGuestInteractions)
        {
            if (!assigned.Add(interaction))
                continue;

            if (!PuzzleRules.TryGetRequiredInteraction(interaction, out var behavior, out var preference) ||
                !AssignRequiredPair(behavior, preference, availableGuests, guests, sourceRooms))
                return false;
        }
        return true;
    }

    private static bool AssignRequiredPair(
        GuestBehaviorTrait behavior, GuestAdjacencyPreferenceType preference,
        List<int> availableGuests, List<GeneratedGuestData> guests, List<GeneratedRoomData> sourceRooms)
    {
        foreach (int actor in availableGuests)
        {
            var oldBehaviors = guests[actor].behaviorTraits;
            guests[actor].behaviorTraits = new List<GuestBehaviorTrait> { behavior };
            foreach (int sensitive in availableGuests)
            {
                if (actor == sensitive || PuzzleRules.GetNeighborConflict(preference, guests[sensitive].behaviorTraits) != NeighborConflict.None)
                    continue;

                bool compatible = true;
                for (int other = 0; other < guests.Count && compatible; other++)
                {
                    if (other == sensitive)
                        continue;
                    if (PuzzleRules.HasNeighborConflict(preference, guests[other], sourceRooms[sensitive], sourceRooms[other]))
                    {
                        compatible = false;
                        break;
                    }

                    foreach (GuestAdjacencyPreference otherPreference in guests[other].adjacencyPreferences)
                    {
                        if (other != actor && PuzzleRules.HasNeighborConflict(
                            otherPreference.type, guests[actor], sourceRooms[other], sourceRooms[actor]))
                        {
                            compatible = false;
                            break;
                        }
                    }
                }

                if (!compatible)
                    continue;

                guests[sensitive].adjacencyPreferences.Clear();
                guests[sensitive].adjacencyPreferences.Add(new GuestAdjacencyPreference { type = preference });
                availableGuests.Remove(actor);
                availableGuests.Remove(sensitive);
                return true;
            }

            guests[actor].behaviorTraits = oldBehaviors;
        }
        return false;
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