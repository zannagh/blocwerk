// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>GET /api/v1/walls/{w}/boulders/{b}/attempts</c> for the companion app: the web boulder page's History, everyone's
/// rows with their names, newest first, for the wall's members only. Who may call at all is
/// <see cref="DeviceApiRoutePostureTests"/>.
/// </summary>
public sealed class WallBoulderAttemptsControllerTests
{
    [Fact]
    public async Task AMember_SeesEveryMembersRows_NewestFirst_WithNames_AndTheirOwnMarked()
    {
        using var h = new WallTestHarness();
        var boulder = await SeedAsync(h);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var at = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        await AddAttemptsAsync(
            h,
            new Attempt { BoulderId = boulder, UserId = h.Owner.Id, Type = AttemptType.Attempt, Timestamp = at },
            new Attempt { BoulderId = boulder, UserId = member.Id, Type = AttemptType.Flash, Timestamp = at.AddHours(1) });

        var rows = Rows(await Controller(h).GetAttempts(h.WallId, boulder));

        Assert.Equal(2, rows.Count);
        Assert.Equal((member.Id, member.Name, "Flash", false), (rows[0].UserId, rows[0].UserName, rows[0].Type, rows[0].Mine));
        Assert.Equal((h.Owner.Id, "Attempt", true), (rows[1].UserId, rows[1].Type, rows[1].Mine));
        Assert.Equal(2, rows.Select(r => r.Id).Intersect(await AttemptIdsAsync(h)).Count()); // a member gets the attempts' own ids
    }

    [Fact]
    public async Task AGuest_GetsTheListWithoutOtherPeoplesAttemptIds_AndKeepsTheirOwn()
    {
        using var h = new WallTestHarness();
        var boulder = await SeedAsync(h);
        var guest = await h.AddMemberAsync("guest@test", WallRole.Guest);
        var theirs = new Attempt { BoulderId = boulder, UserId = h.Owner.Id, Type = AttemptType.Send };
        var own = new Attempt { BoulderId = boulder, UserId = guest.Id, Type = AttemptType.Attempt, Timestamp = theirs.Timestamp.AddHours(-1) };
        await AddAttemptsAsync(h, theirs, own);
        h.ActingUser = guest;

        var rows = Rows(await Controller(h).GetAttempts(h.WallId, boulder));

        Assert.Equal(2, rows.Count);
        Assert.Equal((h.Owner.Id, "Send", theirs.Timestamp, false), (rows[0].UserId, rows[0].Type, rows[0].Timestamp, rows[0].Mine));
        Assert.NotEqual(theirs.Id, rows[0].Id);
        Assert.NotEqual(Guid.Empty, rows[0].Id);
        Assert.Equal((own.Id, true), (rows[1].Id, rows[1].Mine));
    }

    [Fact]
    public async Task AnOutsider_AnotherWall_AndAnUnknownBoulder_AllAnswerABare404()
    {
        using var h = new WallTestHarness();
        var boulder = await SeedAsync(h);
        await AddAttemptsAsync(h, new Attempt { BoulderId = boulder, UserId = h.Owner.Id, Type = AttemptType.Send });

        Assert.IsType<NotFoundResult>(await Controller(h).GetAttempts(Guid.NewGuid(), boulder));
        Assert.IsType<NotFoundResult>(await Controller(h).GetAttempts(h.WallId, Guid.NewGuid()));

        await using (var db = h.CreateContext())
        {
            var outsider = new User { Identifier = "outsider@test", DisplayName = "Outsider" };
            db.Users.Add(outsider);
            await db.SaveChangesAsync();
            h.ActingUser = outsider;
        }

        Assert.IsType<NotFoundResult>(await Controller(h).GetAttempts(h.WallId, boulder));
    }

    private static List<BoulderAscentResponse> Rows(IActionResult result) =>
        Assert.IsType<List<BoulderAscentResponse>>(Assert.IsType<OkObjectResult>(result).Value);

    private static async Task AddAttemptsAsync(WallTestHarness h, params Attempt[] rows)
    {
        await using var db = h.CreateContext();
        db.Attempts.AddRange(rows);
        await db.SaveChangesAsync();
    }

    private static async Task<List<Guid>> AttemptIdsAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.Attempts.Select(a => a.Id).ToListAsync();
    }

    private static WallBoulderAttemptsController Controller(WallTestHarness h) =>
        new(h.BoulderService, h.AttemptService, h.CurrentUser, h.DbContextFactory)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };

    private static async Task<Guid> SeedAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 0);
        return await VisitFixture.SeedBoulderAsync(h, h.WallId);
    }
}
