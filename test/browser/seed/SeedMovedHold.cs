// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Browser.Seed;

/// <summary>Mona's wall after an update that found one hold of her boulder 6 cm away: marked for review, with the move as its reason.</summary>
internal static class SeedMovedHold
{
    public static Guid Add(BlocwerkDbContext db, Wall wall, WallPanel panel, Guid setterId)
    {
        wall.CurrentGeneration = panel.Generation;
        var holds = Enumerable.Range(0, 3).Select(i => new Hold
        {
            WallId = wall.Id, WallPanelId = panel.Id, Generation = panel.Generation, Name = $"Hold {i + 1}",
            X = 0.25 + (0.25 * i), Y = 0.5, Radius = 0.04,
        }).ToList();
        db.Holds.AddRange(holds);
        var boulder = new Boulder
        {
            WallId = wall.Id, Name = "Nudged", Grade = "6A", CreatedByUserId = setterId, Generation = panel.Generation, NeedsReview = true,
        };
        db.Boulders.Add(boulder);
        db.BoulderHolds.AddRange(holds.Select(h => new BoulderHold { BoulderId = boulder.Id, HoldId = h.Id }));
        db.BoulderHoldMoves.Add(new BoulderHoldMove
        {
            WallId = wall.Id, BoulderId = boulder.Id, NewHoldId = holds[1].Id, DistanceMm = 60, Source = HoldMoveSource.ThreeD,
            Outcome = HoldMoveOutcome.Kept, FromGeneration = panel.Generation - 1, ToGeneration = panel.Generation,
        });
        return boulder.Id;
    }
}
