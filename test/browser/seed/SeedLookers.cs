// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// Oda's wall that only gets looked at (tests/wall-for-lookers.spec.mjs): named holds, a boulder, a share link and Piet as a
/// member. Its photo is on the wall as well as on the panel, so a share link's visitor, who cannot list panels, sees it too.
/// </summary>
internal static class SeedLookers
{
    public const string ShareToken = "browser-lookers-share-token";

    public static void Add(BlocwerkDbContext db, Wall wall, WallPanel panel, Guid ownerId, Guid memberId)
    {
        (wall.CurrentGeneration, wall.Photo, wall.PhotoContentType, wall.ShareToken) =
            (panel.Generation, panel.Photo, panel.PhotoContentType, ShareToken);
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = memberId, Role = WallRole.Member });
        var holds = Enumerable.Range(0, 3).Select(i => new Hold
        {
            WallId = wall.Id, WallPanelId = panel.Id, Generation = panel.Generation, Name = $"Hold {i + 1}",
            X = 0.25 + (0.25 * i), Y = 0.5, Radius = 0.04,
        }).ToList();
        db.Holds.AddRange(holds);
        var boulder = new Boulder { WallId = wall.Id, Name = "Looked up", Grade = "6A", CreatedByUserId = ownerId, Generation = panel.Generation };
        db.Boulders.Add(boulder);
        db.BoulderHolds.AddRange(holds.Take(2).Select(h => new BoulderHold { BoulderId = boulder.Id, HoldId = h.Id }));
    }
}
