using System.Collections.Generic;
using System.Linq;
using UnityEngine;

internal static class TutorialTargetResolver
{
    internal static IEnumerable<RectTransform> Resolve(GameManager board, TutorialPanelUI panel,
        GuestCard lastPlaced, GuestCard lastArrival, TutorialTarget target)
    {
        var rooms = board.TutorialRooms;
        var hand = board.TutorialHand;
        if (target.kind == TutorialTargetKind.Reception)
            return One(hand.GetHandContainer() as RectTransform);
        if (target.kind == TutorialTargetKind.WaitingGuests)
            return board.TutorialWaitingCount > 0 ? One(panel.WaitingLabel) : System.Array.Empty<RectTransform>();
        if (target.kind == TutorialTargetKind.Submit)
            return One(board.TutorialSubmit);
        if (target.kind == TutorialTargetKind.Staircases)
            return rooms.SelectMany(r => r.transform.Cast<Transform>())
                .Where(child => child.name == "Staircase").OfType<RectTransform>();
        if (target.kind == TutorialTargetKind.Elevators)
            return rooms.Where(r => r.IsElevator).Select(r => r.transform as RectTransform);
        if (target.kind == TutorialTargetKind.Rooms)
            return rooms.Where(r => r.CanAcceptGuest).Select(r => r.transform as RectTransform);
        if (target.kind == TutorialTargetKind.RoomAmenity)
            return rooms.Where(r => !r.IsElevator && r.HasTrait(target.trait)).Select(r =>
                target.part == TutorialTargetPart.MatchingIcon ? r.TutorialAmenity(target.trait) : r.transform as RectTransform);
        if (target.kind == TutorialTargetKind.FloorRooms)
            return rooms.Where(r => r.CanAcceptGuest && r.MatchesFloorPreference(target.floor))
                .Select(r => r.transform as RectTransform);
        if (target.kind == TutorialTargetKind.ExampleNeighbors)
        {
            // Illustrate geometry independently of guest assignments or a solution.
            var open = rooms.Where(r => r.CanAcceptGuest).ToList();
            foreach (var origin in open)
            {
                var beside = open.FirstOrDefault(origin.IsAdjacentTo);
                if (beside == null)
                    continue;
                if (target.neighbors == TutorialNeighbors.Beside)
                    return new[] { origin.transform as RectTransform, beside.transform as RectTransform };
                var vertical = open.FirstOrDefault(r => r.FloorIndex != origin.FloorIndex && origin.IsNoiseAdjacentTo(r));
                if (vertical != null)
                    return new[] { origin.transform as RectTransform, beside.transform as RectTransform, vertical.transform as RectTransform };
            }
            return System.Array.Empty<RectTransform>();
        }
        if (target.kind == TutorialTargetKind.NeighborRooms)
        {
            var source = target.useBehaviorSource
                ? rooms.FirstOrDefault(r => r.CurrentCard != null && r.CurrentCard.HasBehaviorTrait(target.behavior))
                : lastPlaced != null ? lastPlaced.CurrentRoom : null;
            if (source == null)
                return System.Array.Empty<RectTransform>();

            var conflict = PuzzleRules.GetNeighborConflict(target.adjacency, source.CurrentCard.BehaviorTraits);
            return rooms.Where(room => room.CanAcceptGuest && (target.neighbors switch
            {
                TutorialNeighbors.Beside => source.IsAdjacentTo(room),
                TutorialNeighbors.Above => room.FloorIndex > source.FloorIndex && source.IsNoiseAdjacentTo(room),
                TutorialNeighbors.Below => room.FloorIndex < source.FloorIndex && source.IsNoiseAdjacentTo(room),
                _ => PuzzleRules.IsConflictAdjacent(conflict, source.FloorIndex, source.ColumnIndex,
                    room.FloorIndex, room.ColumnIndex)
            })).Select(r => r.transform as RectTransform);
        }

        var assigned = rooms.Select(r => r.CurrentCard).Where(card => card != null);
        IEnumerable<GuestCard> available = hand.GetCards().Concat(assigned);
        if (target.kind == TutorialTargetKind.RequestedGuest)
        {
            var request = available.SelectMany(c => c.AdjacencyPreferences)
                .FirstOrDefault(p => p.type == GuestAdjacencyPreferenceType.WantsNamedGuestNeighbor);
            return request == null ? System.Array.Empty<RectTransform>() :
                available.Where(c => PuzzleRules.MatchesNeighborName(request.targetGuestName, c.DisplayName))
                    .SelectMany(c => c.TutorialHighlights(target));
        }
        var guests = target.kind switch
        {
            TutorialTargetKind.ReceptionGuest => lastArrival != null && hand.Contains(lastArrival)
                ? new[] { lastArrival }.Concat(hand.GetCards().Where(c => c != lastArrival)) : hand.GetCards(),
            TutorialTargetKind.LastPlacedGuest => One(lastPlaced),
            TutorialTargetKind.AssignedGuest => assigned,
            TutorialTargetKind.GuestRoomPreference => available.Where(c => c.PreferredTraits.Contains(target.trait)),
            TutorialTargetKind.GuestBehavior => available.Where(c => c.HasBehaviorTrait(target.behavior)),
            TutorialTargetKind.GuestRequirement => available.Where(c => c.Requirements.Contains(target.requirement)),
            TutorialTargetKind.GuestAdjacency => available.Where(c => c.AdjacencyPreferences.Any(p => p.type == target.adjacency)),
            TutorialTargetKind.GuestFloor => available.Where(c => c.PreferredFloorPreferences.Contains(target.floor)),
            _ => System.Array.Empty<GuestCard>()
        };
        guests = guests.Where(guest => guest != null);
        if (!target.all)
            guests = guests.Take(1);
        return guests.SelectMany(guest => guest.TutorialHighlights(target));
    }

    private static IEnumerable<T> One<T>(T value) where T : UnityEngine.Object
    {
        if (value != null)
            yield return value;
    }
}
