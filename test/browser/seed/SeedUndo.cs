// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.WallUndo;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// Uma's wall right after a confirmed update that can be undone: three old holds carried to new ones, one new hold, a
/// boulder from before, one set since that can come along, one that cannot, a hold edited since, and a 3D model made with
/// the update.
/// </summary>
internal static class SeedUndo
{
    public static void Add(BlocwerkDbContext db, Wall wall, WallPanel old, Guid ownerId)
    {
        wall.CurrentGeneration = 2;
        old.CreatedAt = DateTimeOffset.UtcNow.AddDays(-90);
        var panel = new WallPanel { WallId = wall.Id, Photo = SeedImages.Jpeg(2048, 1024, 131), PhotoContentType = "image/jpeg", Generation = 2 };
        db.WallPanels.Add(panel);
        (wall.Photo, wall.PhotoContentType) = (panel.Photo, panel.PhotoContentType);
        var before = Enumerable.Range(0, 3).Select(i => Hold(wall, old, i)).ToList();
        var after = Enumerable.Range(0, 3).Select(i => Hold(wall, panel, i)).ToList();
        var fresh = Hold(wall, panel, 3);
        fresh.Name = "New hold";
        db.Holds.AddRange([.. before, .. after, fresh]);
        db.HoldGenerationLinks.AddRange(before.Select((h, i) => new HoldGenerationLink
        {
            WallId = wall.Id, OldHoldId = h.Id, NewHoldId = after[i].Id, FromGeneration = 1, ToGeneration = 2,
        }));

        var boulder = Boulder(db, wall, ownerId, "From before", after[0], after[1]);
        Boulder(db, wall, ownerId, "Set since, comes along", after[1], after[2]);
        Boulder(db, wall, ownerId, "Set since, stays behind", fresh);
        var was = new BoulderState(boulder.Id, false, false, false, 1, Marks(before[0], before[1]));
        var now = was with { Generation = 2, Marks = Marks(after[0], after[1]) };
        db.WallUpdateRecords.Add(new WallUpdateRecord
        {
            WallId = wall.Id,
            FromGeneration = 1,
            ToGeneration = 2,
            StartedAt = DateTimeOffset.UtcNow.AddHours(-2),
            AppliedAt = DateTimeOffset.UtcNow.AddHours(-1),
            AppliedByUserId = ownerId,
            BeforeJson = new WallState([was], [], [], new Dictionary<Guid, string>(), false).ToJson(),

            // No fingerprints: every hold of the update reads as edited since, so the list on the page is filled.
            AfterJson = new WallState([now], [], [panel.Id], new Dictionary<Guid, string>(), false).ToJson(),
        });
        SeedView3D.AddGeometry(db, wall.Id);
    }

    private static Hold Hold(Wall wall, WallPanel panel, int i) => new()
    {
        WallId = wall.Id, WallPanelId = panel.Id, Generation = panel.Generation, Name = $"Hold {i + 1}", X = 0.2 + (0.2 * i), Y = 0.5, Radius = 0.04,
    };

    private static Boulder Boulder(BlocwerkDbContext db, Wall wall, Guid ownerId, string name, params Hold[] holds)
    {
        var boulder = new Boulder { WallId = wall.Id, Name = name, Grade = "6A", CreatedByUserId = ownerId, Generation = 2 };
        db.Boulders.Add(boulder);
        db.BoulderHolds.AddRange(holds.Select(h => new BoulderHold { BoulderId = boulder.Id, HoldId = h.Id }));
        return boulder;
    }

    private static List<MarkState> Marks(params Hold[] holds) =>
        holds.Select(h => new MarkState(h.Id, Blocwerk.Core.Enums.HoldType.Normal, Blocwerk.Core.Enums.HoldUsage.HandAndFoot)).ToList();
}
