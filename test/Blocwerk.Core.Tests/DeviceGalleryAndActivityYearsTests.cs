// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>GET /api/v1/walls/{w}/gallery</c> (the web gallery's full list, with the "Current photo" and "Earlier photo" tiles)
/// and the Activity page's year selector (<c>/api/v1/me/activity-years</c>, <c>/activity-grid/{year}</c>).
/// </summary>
public sealed class DeviceGalleryAndActivityYearsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(WallRole.Admin)]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task EveryoneOnTheWall_ReadsTheGallery_WithTheCurrentAndEarlierPhotos(WallRole? role)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await AddResetPhotoAsync(h);
        if (role is { } r)
        {
            h.ActingUser = await h.AddMemberAsync($"{r}@test", r);
        }

        var items = Items(await Gallery(h).List(h.WallId));

        Assert.Equal(["WallPhoto", "ResetPhoto"], items.Select(i => i.Source));
        Assert.Equal(["Current photo", "Earlier photo"], items.Select(i => i.Label));
        Assert.Equal(h.WallId, items[0].Id);
        Assert.All(items, i => Assert.Equal(i.Sha is null ? null : $"/api/walls/{h.WallId}/a/{i.Sha}", i.Url));
    }

    [Fact]
    public async Task TheGallery_IsPaged()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await AddResetPhotoAsync(h);

        Assert.Equal(["ResetPhoto"], Items(await Gallery(h).List(h.WallId, skip: 1, take: 5)).Select(i => i.Source));
        Assert.Single(Items(await Gallery(h).List(h.WallId, take: 0)));
    }

    [Fact]
    public async Task AnotherAccount_AndAnUnknownWall_Get404()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var unknown = await Gallery(h).List(Guid.NewGuid());
        h.ActingUser = await OutsiderAsync(h);

        Assert.IsType<NotFoundResult>((await Gallery(h).List(h.WallId)).Result);
        Assert.IsType<NotFoundResult>(unknown.Result);
    }

    [Fact]
    public void TheGallery_TakesALinkedDeviceKeyOnly()
    {
        var type = typeof(DeviceWallGalleryReadsController);
        Assert.Equal(BlocwerkPolicies.DeviceApiKey, type.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        Assert.NotNull(type.GetCustomAttribute<DeviceKeyOnlyAttribute>());
        Assert.NotNull(type.GetCustomAttribute<DeviceKeySyncRateLimitAttribute>());
    }

    [Fact]
    public async Task TheYears_GoBackPast260Weeks_AndAnOldYearHasItsGrid()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using (var db = h.CreateContext())
        {
            db.HangboardSessions.Add(new HangboardSession { UserId = h.Owner.Id, Timestamp = new DateTimeOffset(2019, 6, 12, 10, 0, 0, TimeSpan.Zero) });
            await db.SaveChangesAsync();
        }

        var years = Assert.IsAssignableFrom<IReadOnlyList<int>>(Assert.IsType<OkObjectResult>((await Years(h).Years()).Result).Value);
        Assert.Equal(2019, years.Min());
        Assert.Contains(DateTimeOffset.UtcNow.Year, years);

        var grid = Assert.IsAssignableFrom<IReadOnlyList<DayActivityResponse>>(
            Assert.IsType<OkObjectResult>((await Years(h).YearGrid(2019)).Result).Value);
        Assert.Equal(0, grid.Count % 7);
        Assert.Contains(grid, d => d.Date == new DateOnly(2019, 6, 12) && d.Intensity > 0);
    }

    [Fact]
    public async Task AnotherAccount_SeesOnlyItsOwnYears()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using (var db = h.CreateContext())
        {
            db.HangboardSessions.Add(new HangboardSession { UserId = h.Owner.Id, Timestamp = new DateTimeOffset(2019, 6, 12, 10, 0, 0, TimeSpan.Zero) });
            await db.SaveChangesAsync();
        }

        h.ActingUser = await OutsiderAsync(h);
        var years = Assert.IsAssignableFrom<IReadOnlyList<int>>(Assert.IsType<OkObjectResult>((await Years(h).Years()).Result).Value);
        Assert.Equal([DateTimeOffset.UtcNow.Year], years);
        var grid = Assert.IsAssignableFrom<IReadOnlyList<DayActivityResponse>>(
            Assert.IsType<OkObjectResult>((await Years(h).YearGrid(2019)).Result).Value);
        Assert.All(grid, d => Assert.Equal(0, d.Intensity));
    }

    [Theory]
    [InlineData(1899)]
    [InlineData(9999)]
    public async Task AYearOutOfRange_Is400(int year)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);

        var refused = Assert.IsType<BadRequestObjectResult>((await Years(h).YearGrid(year)).Result);
        Assert.IsType<ApiErrorResponse>(refused.Value);
    }

    [Fact]
    public void TheYears_TakeAnyPersonalKey_AsTheOtherProgressionReads()
    {
        Assert.Equal(BlocwerkPolicies.UserApiKey, typeof(MeActivityYearsController).GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        Assert.Equal(
            typeof(MeProgressionController).GetCustomAttribute<AuthorizeAttribute>()!.Policy,
            typeof(MeActivityYearsController).GetCustomAttribute<AuthorizeAttribute>()!.Policy);
    }

    private static IReadOnlyList<DeviceGalleryItem> Items(ActionResult<IReadOnlyList<DeviceGalleryItem>> result) =>
        Assert.IsAssignableFrom<IReadOnlyList<DeviceGalleryItem>>(Assert.IsType<OkObjectResult>(result.Result).Value);

    private static async Task AddResetPhotoAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        db.WallResets.Add(new WallReset
        {
            WallId = h.WallId,
            PreviousPhoto = [4, 5, 6],
            PreviousPhotoContentType = "image/jpeg",
            ResetAt = DateTimeOffset.UtcNow.AddYears(-1),
            ResetByUserId = h.Owner.Id,
        });
        await db.SaveChangesAsync();
    }

    private static async Task<User> OutsiderAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = "outsider@test", DisplayName = "Outsider" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static DeviceWallGalleryReadsController Gallery(WallTestHarness h) =>
        new(h.WallImageService, h.DbContextFactory, h.CurrentUser) { ControllerContext = DeviceContext() };

    private static MeActivityYearsController Years(WallTestHarness h) =>
        new(new ProgressionService(h.DbContextFactory, h.CurrentUser, h.WallService, NullLogger<ProgressionService>.Instance))
        {
            ControllerContext = DeviceContext(),
        };

    private static ControllerContext DeviceContext() =>
        new() { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } };
}
