// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// Noor's wall of two panels after an update, with a boulder marked for review: each of its holds was carried from the old
/// photo to a slightly lower place on the new one, for the comparison slider. A second boulder stayed behind: its holds are
/// only on the old photo.
/// </summary>
internal static class SeedCompare
{
    public static Guid Add(BlocwerkDbContext db, Wall wall, IReadOnlyList<WallPanel> oldPanels, Guid setterId)
    {
        wall.CurrentGeneration = 2;
        var boulder = new Boulder { WallId = wall.Id, Name = "Moved a bit", Grade = "6A", CreatedByUserId = setterId, Generation = 2, NeedsReview = true };
        db.Boulders.Add(boulder);
        foreach (var old in oldPanels)
        {
            old.CreatedAt = DateTimeOffset.UtcNow.AddDays(-90);
            var panel = new WallPanel
            {
                WallId = wall.Id, Col = old.Col, Row = old.Row, Generation = 2,
                Photo = SeedImages.Jpeg(2048, 1024, 160 + old.Col), PhotoContentType = "image/jpeg",
            };
            db.WallPanels.Add(panel);
            if (old.Col == 0)
            {
                (wall.Photo, wall.PhotoContentType) = (panel.Photo, panel.PhotoContentType);
            }

            for (var i = 0; i < 3; i++)
            {
                var before = Hold(wall, old, i, 0.35);
                var after = Hold(wall, panel, i, 0.55);
                db.Holds.AddRange(before, after);
                db.HoldGenerationLinks.Add(new HoldGenerationLink
                {
                    WallId = wall.Id, OldHoldId = before.Id, NewHoldId = after.Id, FromGeneration = 1, ToGeneration = 2,
                });
                db.BoulderHolds.Add(new BoulderHold { BoulderId = boulder.Id, HoldId = after.Id });
            }
        }

        AddLeftBehind(db, wall, oldPanels.Single(p => p.Col == 0), setterId);
        return boulder.Id;
    }

    // The id is fixed because the seeded world carries one boulder per wall.
    private static void AddLeftBehind(BlocwerkDbContext db, Wall wall, WallPanel old, Guid setterId)
    {
        var boulder = new Boulder
        {
            Id = Guid.Parse("0b1d0000-0000-4000-8000-00000000f402"), WallId = wall.Id, Name = "Left behind", CreatedByUserId = setterId,
            Generation = 1, IsHistoric = true,
        };
        db.Boulders.Add(boulder);
        var hold = Hold(wall, old, 1, 0.75);
        db.Holds.Add(hold);
        db.BoulderHolds.Add(new BoulderHold { BoulderId = boulder.Id, HoldId = hold.Id });
    }

    private static Hold Hold(Wall wall, WallPanel panel, int i, double y) => new()
    {
        WallId = wall.Id, WallPanelId = panel.Id, Generation = panel.Generation, X = 0.25 + (0.25 * i), Y = y, Radius = 0.05,
    };
}
