
using System.Collections.Generic;
using UnityEngine;

public static class RuntimeLevelGenerator
{
    public static LevelConfig Generate(LevelGeneratorSettings settings, int seed, int maxAttempts = 300)
    {
        if (TryGenerate(settings, seed, maxAttempts, out LevelConfig level, out _, out string error))
            return level;

        Debug.LogError(error);
        return null;
    }

    public static bool TryGenerate(
        LevelGeneratorSettings settings, int seed, int maxAttempts,
        out LevelConfig level, out int attempts, out string error)
    {
        level = null;
        attempts = 0;
        error = GetConfigurationError(settings, maxAttempts);
        if (error != null)
        {
            error = $"Invalid generator configuration: {error}";
            return false;
        }

        Random.State previousState = Random.state;
        try
        {
            Random.InitState(seed);
            while (attempts < maxAttempts)
            {
                attempts++;
                List<GeneratedRoomData> rooms = LevelGenerator.GenerateRooms(settings);
                List<GeneratedGuestData> guests = LevelGenerator.GenerateGuests(settings, rooms);

                if (guests.Count != settings.guestCount ||
                    !LevelValidator.IsInterestingPuzzle(rooms, guests) ||
                    !LevelValidator.HasMeaningfulRequiredInteractions(rooms, guests, settings.requiredGuestInteractions))
                    continue;

                level = CreateLevelConfig(rooms, guests);
                return true;
            }

            error = $"No valid puzzle for '{settings.name}' with seed {seed} after {attempts} attempts " +
                    $"({settings.guestCount} guests). Check room traits, difficulty, and required interactions.";
            return false;
        }
        finally
        {
            Random.state = previousState;
        }
    }

    private static string GetConfigurationError(LevelGeneratorSettings settings, int maxAttempts)
    {
        if (settings == null || settings.ruleset == null ||
            settings.ruleset.allowedTraits == null || settings.ruleset.allowedTraits.Count == 0)
            return "generator settings, a ruleset, and at least one room trait are required.";

        if (settings.possibleGuestNames == null || settings.possibleGuestNames.Count == 0)
            return "at least one guest name is required.";

        if (settings.floorCount <= 0 || settings.roomsPerFloor <= 0 || settings.guestCount <= 0 || maxAttempts <= 0)
            return "floor count, rooms per floor, guest count, and attempt limit must be positive.";

        if (settings.minTraitsPerRoom < 0 || settings.maxTraitsPerRoom < settings.minTraitsPerRoom ||
            settings.minPreferencesPerGuest < 0 || settings.maxPreferencesPerGuest < settings.minPreferencesPerGuest)
            return "trait and preference ranges must be nonnegative and ordered.";

        long availableRooms = (long)settings.floorCount * settings.roomsPerFloor;
        var closedByFloor = new Dictionary<int, int>();
        if (settings.closedRoomRules != null)
        {
            foreach (ClosedRoomRule rule in settings.closedRoomRules)
            {
                if (rule == null)
                    continue;

                if (rule.floorIndex < 1 || rule.floorIndex > settings.floorCount ||
                    rule.closedRoomCount < 0 || rule.closedRoomCount > settings.roomsPerFloor)
                    return $"invalid room closure on floor {rule.floorIndex}.";

                if (closedByFloor.ContainsKey(rule.floorIndex))
                    return $"multiple room closure rules for floor {rule.floorIndex}.";

                closedByFloor.Add(rule.floorIndex, rule.closedRoomCount);
                availableRooms -= rule.closedRoomCount;
            }
        }

        if (availableRooms < settings.guestCount)
            return $"{settings.guestCount} guests require at least that many open rooms, but only {availableRooms} are available.";

        if (settings.requiredGuestInteractions != null)
        {
            var interactions = new HashSet<GuestInteractionType>(settings.requiredGuestInteractions);
            foreach (GuestInteractionType interaction in interactions)
            {
                if (!System.Enum.IsDefined(typeof(GuestInteractionType), interaction))
                    return $"unknown required interaction '{interaction}'.";

                if (!CanGenerateNeighborPair(settings, closedByFloor, interaction == GuestInteractionType.PartyNoise))
                    return $"{interaction} cannot be generated with neighboring open rooms in this layout.";
            }

            if (interactions.Count * 2 > settings.guestCount)
                return $"{interactions.Count} required interactions need {interactions.Count * 2} distinct guests.";
        }

        return null;
    }

    private static bool CanGenerateNeighborPair(
        LevelGeneratorSettings settings, Dictionary<int, int> closedByFloor, bool allowsVertical)
    {
        int elevatorColumn = Mathf.Clamp(settings.elevatorColumnIndex, 0, settings.roomsPerFloor);
        bool canFitHorizontalPair = elevatorColumn >= 2 || settings.roomsPerFloor - elevatorColumn >= 2;
        bool previousFloorHasOpenRoom = false;
        for (int floor = 1; floor <= settings.floorCount; floor++)
        {
            closedByFloor.TryGetValue(floor, out int closed);
            int open = settings.roomsPerFloor - closed;
            if ((canFitHorizontalPair && open >= 2) ||
                (allowsVertical && previousFloorHasOpenRoom && open > 0))
                return true;

            previousFloorHasOpenRoom = open > 0;
        }

        return false;
    }

    private static LevelConfig CreateLevelConfig(
        List<GeneratedRoomData> rooms,
        List<GeneratedGuestData> guests)
    {
        LevelConfig level = ScriptableObject.CreateInstance<LevelConfig>();

        foreach (GeneratedRoomData room in rooms)
        {
            level.rooms.Add(new LevelRoomEntry
            {
                roomNumber = room.roomNumber,
                slotType = room.slotType,
                availability = room.availability,
                elevatorStatus = room.elevatorStatus,
                floorIndex = room.floorIndex,
                columnIndex = room.columnIndex,
                traits = new List<RoomTrait>(room.traits)
            });
        }

        foreach (GeneratedGuestData guest in guests)
        {
            List<GuestAdjacencyPreference> adjacency = new();

            foreach (GuestAdjacencyPreference pref in guest.adjacencyPreferences)
            {
                adjacency.Add(new GuestAdjacencyPreference
                {
                    type = pref.type,
                    targetGuestName = pref.targetGuestName
                });
            }

            level.guests.Add(new LevelGuestEntry
            {
                guestName = guest.guestName,
                preferredTraits =
                    new List<RoomTrait>(guest.preferredTraits),
                preferredFloorPreferences =
                    new List<FloorPreference>(guest.preferredFloorPreferences),
                adjacencyPreferences = adjacency,
                behaviorTraits =
                    new List<GuestBehaviorTrait>(guest.behaviorTraits),
                requirements =
                    new List<GuestRequirement>(guest.requirements)
            });
        }

        return level;
    }
}
