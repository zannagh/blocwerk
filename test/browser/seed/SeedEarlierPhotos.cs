// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.WallUndo;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// Enya's wall of two panels after two updates: the first one replaced only the centre photo, the second one both and can
/// still be undone. One boulder stayed behind on the very first centre photo.
/// </summary>
internal static class SeedEarlierPhotos
{
    public static Guid Add(BlocwerkDbContext db, Wall wall, IReadOnlyList<WallPanel> first, Guid ownerId, int seed)
    {
        var (longAgo, justNow) = (DateTimeOffset.UtcNow.AddDays(-40), DateTimeOffset.UtcNow.AddHours(-1));
        foreach (var panel in first)
        {
            panel.CreatedAt = DateTimeOffset.UtcNow.AddDays(-90);
        }

        var centre = first.Single(p => p.Col == 0);
        var second = Panel(wall, 0, 2, seed, longAgo);
        List<WallPanel> live = [Panel(wall, 0, 3, seed + 1, justNow), Panel(wall, first.Single(p => p.Col != 0).Col, 3, seed + 2, justNow)];
        db.WallPanels.AddRange([second, .. live]);
        db.WallResets.AddRange(Reset(wall, centre, longAgo, ownerId), Reset(wall, second, justNow, ownerId));
        (wall.CurrentGeneration, wall.Photo, wall.PhotoContentType) = (3, live[0].Photo, live[0].PhotoContentType);
        db.WallUpdateRecords.Add(new WallUpdateRecord
        {
            WallId = wall.Id,
            FromGeneration = 2,
            ToGeneration = 3,
            StartedAt = justNow.AddHours(-1),
            AppliedAt = justNow,
            AppliedByUserId = ownerId,
            BeforeJson = State([]),
            AfterJson = State(live.ConvertAll(p => p.Id)),
        });
        return AddLeftBehind(db, wall, centre, ownerId);
    }

    private static Guid AddLeftBehind(BlocwerkDbContext db, Wall wall, WallPanel centre, Guid ownerId)
    {
        var boulder = new Boulder { WallId = wall.Id, Name = "From the first photo", CreatedByUserId = ownerId, Generation = 1, IsHistoric = true };
        db.Boulders.Add(boulder);
        for (var i = 0; i < 3; i++)
        {
            var hold = new Hold { WallId = wall.Id, WallPanelId = centre.Id, Generation = 1, X = 0.25 + (0.25 * i), Y = 0.6, Radius = 0.05 };
            db.Holds.Add(hold);
            db.BoulderHolds.Add(new BoulderHold { BoulderId = boulder.Id, HoldId = hold.Id });
        }

        return boulder.Id;
    }

    private static string State(List<Guid> panels) => new WallState([], [], panels, new Dictionary<Guid, string>(), false).ToJson();

    private static WallPanel Panel(Wall wall, int col, int generation, int seed, DateTimeOffset at) => new()
    {
        WallId = wall.Id, Col = col, Generation = generation, Photo = SeedImages.Jpeg(2048, 1024, seed), PhotoContentType = "image/jpeg", CreatedAt = at,
    };

    private static WallReset Reset(Wall wall, WallPanel centre, DateTimeOffset at, Guid ownerId) => new()
    {
        WallId = wall.Id, Generation = centre.Generation, PreviousPhoto = centre.Photo, PreviousPhotoContentType = centre.PhotoContentType,
        ResetAt = at, ResetByUserId = ownerId,
    };
}
