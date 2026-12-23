// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests.EarlierPhotos;

/// <summary>The app's two routes for earlier photos: who gets which status, what is answered, and that a retry is harmless.</summary>
public sealed class DeviceEarlierPhotosControllerTests
{
    [Fact]
    public async Task AnAdmin_ReadsTheList_AndRemovesAPhoto_AlsoTwice()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        k.H.ActingUser = await k.H.AddMemberAsync("admin@test", WallRole.Admin);

        var photo = Assert.Single(await ListAsync(k));
        Assert.Equal(("panel", k.OldPanel, EarlierPhotoKit.Hex(k.Shown), 3), (photo.Kind, photo.Id, photo.Sha, photo.ReplacedBy));
        Assert.Null(photo.RemovedAt);

        for (var i = 0; i < 2; i++)
        {
            var answer = Assert.IsType<OkObjectResult>(await Controller(k).Remove(k.H.WallId, photo.Kind, photo.Id, default));
            Assert.False(Assert.IsType<EarlierPhotoRemoval>(answer.Value).ScanOriginalStays);
        }

        var removed = Assert.Single(await ListAsync(k));
        Assert.NotNull(removed.RemovedAt);
        Assert.Equal(k.H.ActingUser.Name, removed.RemovedBy);
        Assert.DoesNotContain(await k.EverythingAsync(), f => f.Sha == EarlierPhotoKit.Hex(k.Shown));
    }

    [Fact]
    public async Task AMember_Gets403_AnOutsider404_AndThePhotoStays()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();
        var member = await k.H.AddMemberAsync("member@test", WallRole.Member);
        var outsider = await AccessRequestKit.StrangerAsync(k.H, "outsider");

        foreach (var (who, status) in new[] { (member, 403), (outsider, 404) })
        {
            k.H.ActingUser = who;
            Assert.Equal(status, Status(await Controller(k).List(k.H.WallId, default)));
            Assert.Equal(status, Status(await Controller(k).Remove(k.H.WallId, "panel", k.OldPanel, default)));
        }

        k.H.ActingUser = k.H.Owner;
        Assert.Null(Assert.Single(await ListAsync(k)).RemovedAt);
    }

    [Fact]
    public async Task TodaysPhoto_IsRefusedWithTheSentence_AndAnUnknownKindIsNoRoute()
    {
        using var k = new EarlierPhotoKit();
        await k.SeedAsync();

        var refused = Assert.IsType<ObjectResult>(await Controller(k).Remove(k.H.WallId, "panel", k.LivePanel, default));

        Assert.Equal((400, EarlierPhotoService.TodaysMessage), (refused.StatusCode, Assert.IsType<ApiErrorResponse>(refused.Value).Message));
        Assert.Equal(404, Status(await Controller(k).Remove(k.H.WallId, "0", k.OldPanel, default)));
    }

    private static DeviceEarlierPhotosController Controller(EarlierPhotoKit k) =>
        new(k.H.DbContextFactory, k.H.CurrentUser, k.Service());

    private static async Task<IReadOnlyList<EarlierPhotoResponse>> ListAsync(EarlierPhotoKit k) =>
        Assert.IsAssignableFrom<IReadOnlyList<EarlierPhotoResponse>>(
            Assert.IsType<OkObjectResult>(await Controller(k).List(k.H.WallId, default)).Value);

    private static int? Status(IActionResult answer) =>
        answer is ObjectResult body ? body.StatusCode : Assert.IsType<StatusCodeResult>(answer, exactMatch: false).StatusCode;
}
