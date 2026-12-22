// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The time zone a person's own device reports: unknown until then, stored by the profile route, refused when it is no
/// zone, told to the person's own devices only, and gone with the account.
/// </summary>
public sealed class TimeZoneSettingTests
{
    [Fact]
    public async Task TheDeviceRoute_StoresTheZone_AndLeavesItAloneWhenNotSent()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var other = await h.AddMemberAsync("other@test", WallRole.Member);
        var controller = MeProfileControllerTests.Controller(h, h.Owner);
        Assert.Null(Body(await controller.Get()).TimeZone);

        Assert.Equal("America/Denver", Body(await controller.Patch(Json("""{ "timeZone": "America/Denver" }"""))).TimeZone);
        Assert.Equal("America/Denver", Body(await controller.Patch(Json("""{ "gradeScale": "v" }"""))).TimeZone);

        Assert.Equal("America/Denver", await StoredAsync(h, h.Owner.Id));
        Assert.Null(await StoredAsync(h, other.Id));
    }

    [Theory]
    [InlineData("""{ "gradeScale": "v", "timeZone": "Mars/Olympus_Mons" }""")]
    [InlineData("""{ "gradeScale": "v", "timeZone": null }""")]
    [InlineData("""{ "gradeScale": "v", "timeZone": 2 }""")]
    public async Task SomethingThatIsNoZone_IsRefused_AndChangesNothing(string body)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var controller = MeProfileControllerTests.Controller(h, h.Owner);
        await controller.Patch(Json("""{ "timeZone": "Europe/Berlin" }"""));

        Assert.IsType<BadRequestObjectResult>(await controller.Patch(Json(body)));

        var read = Body(await controller.Get());
        Assert.Equal(("Europe/Berlin", "font"), (read.TimeZone, read.GradeScale));
        await Assert.ThrowsAsync<ArgumentException>(() => MeProfileControllerTests.RealCurrentUser(h, h.Owner).SetTimeZoneAsync("nowhere"));
    }

    [Fact]
    public async Task AChange_IsToldToThePersonsOwnDevices_AndNobodyElse()
    {
        using var fixture = new SocialFeedFixture();
        await fixture.SeedAsync();

        await fixture.ChangeAsync<User>(u => u.Id == fixture.OwnerId, (u, _) => u.TimeZoneId = "Europe/Berlin");

        var row = Assert.Single(await fixture.RowsAsync());
        Assert.Equal(FeedKinds.UserProfile, row.Kind);
        Assert.Equal((FeedAudience.User, (Guid?)fixture.OwnerId, (Guid?)null), (row.Audience, row.AudienceUserId, row.WallId));
    }

    [Fact]
    public async Task AnErasure_ForgetsTheZone()
    {
        using var h = new WallTestHarness();
        var fixture = await DeletionFixture.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == fixture.LeaverId).ExecuteUpdateAsync(s => s.SetProperty(u => u.TimeZoneId, "Europe/Berlin"));
        }

        Assert.True(await fixture.Service.DeleteAsync(fixture.LeaverId));

        Assert.Null(await StoredAsync(h, fixture.LeaverId));
    }

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

    private static MeProfileResponse Body(IActionResult result) =>
        Assert.IsType<MeProfileResponse>(Assert.IsType<OkObjectResult>(result).Value);

    private static async Task<string?> StoredAsync(WallTestHarness h, Guid userId)
    {
        await using var db = h.CreateContext();
        return (await db.Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == userId)).TimeZoneId;
    }
}
