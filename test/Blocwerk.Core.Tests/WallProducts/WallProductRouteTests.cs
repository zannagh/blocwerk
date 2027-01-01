// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>The two routes a wall's version is read by, and what two editors and an unchanged save do to it.</summary>
public sealed class WallProductRouteTests
{
    [Fact]
    public async Task ThePictureRoute_WithAWall_AnswersThatWallsReaders_Only()
    {
        using var s = await WallProductScene.CreateAsync();
        var sha = (await s.ChangeAsync(s.H.WallId, new WallProductEdit { Image = FieldUpdate<byte[]?>.Set(Picture(SkiaSharp.SKColors.Red)) })).WallImageSha!;
        var products = HoldProductServiceTests.Service(s.H);
        Task<IResult> Serve() => HoldProductImageEndpoints.ServeWallAsync(s.H.WallId, s.ProductId, sha, null, Context(), products, s.Walls());

        Assert.IsNotType<NotFound>(await Serve());
        s.H.ActingUser = new User { Identifier = "stranger", DisplayName = "stranger" };
        Assert.IsType<NotFound>(await Serve());
    }

    [Fact]
    public async Task TheWallsProductRoute_SaysWhatTheWallChanged()
    {
        using var s = await WallProductScene.CreateAsync();
        await s.ChangeAsync(s.H.WallId, Link("https://ours.example/"));
        var controller = new DeviceHoldProductsController(
            HoldProductServiceTests.Service(s.H), s.Walls(), s.H.DbContextFactory, s.H.CurrentUser,
            Automation.AutomationApiFixture.Audit(s.H, Automation.AutomationApiFixture.Journal(s.H)));

        var answer = Assert.IsType<DeviceHoldProduct>(Assert.IsType<OkObjectResult>(await controller.GetForWall(s.H.WallId, s.ProductId)).Value);

        Assert.Equal(("https://ours.example/", true), (answer.BuyUrl, answer.ChangedForWall));
        Assert.IsType<NotFoundResult>(await controller.GetForWall(Guid.NewGuid(), s.ProductId));
    }

    [Fact]
    public async Task APanelHold_ReadsAMemberTheWallNoLongerHasAsNone_AndTheOnlyWayToMount()
    {
        using var s = await WallProductScene.CreateAsync();
        var view = await s.ChangeAsync(
            s.H.WallId,
            new WallProductEdit
            {
                SetMembers = FieldUpdate<IReadOnlyList<HoldSetMember>?>.Set([new(B, "B")]),
                Mounts = FieldUpdate<HoldMounts>.Set(HoldMounts.Screw),
            },
            confirmed: 1);

        var hold = DevicePanelHold.From(await s.HoldAsync(s.Holds[0].Id), product: view);

        Assert.Equal((null, "Screw"), (hold.SetMemberId, Assert.Single(hold.Mount!)));
    }

    [Fact]
    public async Task ASecondEditor_WhoReadAnOlderVersion_IsRefused_AlsoAfterAReset()
    {
        using var s = await WallProductScene.CreateAsync();
        var seen = (await s.ChangeAsync(s.H.WallId, Link("https://one.example/"))).OwnVersion;
        await s.ChangeAsync(s.H.WallId, Link("https://two.example/"));

        await Assert.ThrowsAsync<WallProductChangedException>(() => s.Walls().UpdateAsync(s.H.WallId, s.ProductId, Link("https://late.example/"), seen));
        await Assert.ThrowsAsync<WallProductChangedException>(() => s.Walls().ResetAsync(s.H.WallId, s.ProductId, seen));

        // After a reset the counter starts again; the row does not.
        await s.ResetAsync(s.H.WallId);
        await s.ChangeAsync(s.H.WallId, Link("https://three.example/"));
        await Assert.ThrowsAsync<WallProductChangedException>(() => s.Walls().UpdateAsync(s.H.WallId, s.ProductId, Link("https://late.example/"), seen));
    }

    [Fact]
    public async Task SavingWhatIsThere_DoesNotQueueADeclinedChangeAgain()
    {
        using var s = await WallProductScene.CreateAsync();
        var members = new HoldSetMember[] { new(A, "Small"), new(B, "B") };
        var version = (await s.ChangeAsync(s.H.WallId, Set(members))).OwnVersion;
        await using (var db = s.H.CreateContext())
        {
            (await db.WallHoldProducts.SingleAsync()).InQueue = false;
            await db.SaveChangesAsync();
        }

        var after = await s.ChangeAsync(s.H.WallId, Set(members));

        Assert.Equal(version, after.OwnVersion);
        await using var check = s.H.CreateContext();
        Assert.False((await check.WallHoldProducts.SingleAsync()).InQueue);
    }

    [Fact]
    public async Task APriceThatRoundsToNothing_IsRefused()
    {
        using var s = await WallProductScene.CreateAsync();
        var tiny = new WallProductEdit
        {
            Prices = FieldUpdate<IReadOnlyList<HoldPrice>?>.Set([new(HoldPriceRegion.Eu, 0.001m, "EUR")]),
        };

        await Assert.ThrowsAsync<UserFacingException>(() => s.ChangeAsync(s.H.WallId, tiny));
    }

    private static DefaultHttpContext Context()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var http = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        http.Request.Method = HttpMethods.Get;
        http.Response.Body = new MemoryStream();
        return http;
    }
}
