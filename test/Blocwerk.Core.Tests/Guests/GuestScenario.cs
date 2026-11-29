// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Tests.Guests;

/// <summary>A seeded wall with one boulder, a read-only guest, and a row of every kind a route can name the wall by.</summary>
internal sealed record GuestScenario(User Guest, Guid BoulderId, Guid CommentId, Guid CaptureId, Guid RefreshId)
{
    public static async Task<GuestScenario> SeedAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 2);
        var boulder = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        var guest = await h.AddMemberAsync("guest@test", WallRole.Guest);

        await using var db = h.CreateContext();
        var comment = new BoulderComment { BoulderId = boulder, UserId = h.Owner.Id, Text = "owner" };
        var capture = new WallCapture { WallId = h.WallId, CreatedByUserId = h.Owner.Id };
        var refresh = new WallRefresh { WallId = h.WallId, CreatedByUserId = h.Owner.Id };
        db.AddRange(comment, capture, refresh);
        await db.SaveChangesAsync();
        return new GuestScenario(guest, boulder, comment.Id, capture.Id, refresh.Id);
    }
}
