// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.TopLogger;
using Blocwerk.Core.Tests.Apns;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary><c>POST /api/v1/me/terms</c> and the <c>termsAcceptedAt</c> of <c>GET /api/v1/me/account</c>, over the real terms service.</summary>
public sealed class MeTermsControllerTests
{
    [Fact]
    public async Task Accept_StampsTheAccount_AndIsIdempotent()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var earlier = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == h.Owner.Id).ExecuteUpdateAsync(x => x.SetProperty(u => u.TermsAcceptedAt, earlier));
        }

        var controller = Controller(new TermsService(h.DbContextFactory, h.CurrentUser));
        Assert.IsType<NoContentResult>(await controller.Accept(default));
        Assert.IsType<NoContentResult>(await controller.Accept(default));

        Assert.Equal(earlier, await AcceptedAtAsync(h));
    }

    [Fact]
    public async Task Accept_StampsAnAccountThatHasNotAgreed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await h.WithdrawOwnerTermsAsync();

        Assert.IsType<NoContentResult>(await Controller(new TermsService(h.DbContextFactory, h.CurrentUser)).Accept(default));

        Assert.NotNull(await AcceptedAtAsync(h));
    }

    [Fact]
    public async Task Accept_IsRefusedForAKioskTablet_AndStampsNothing()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await h.WithdrawOwnerTermsAsync();
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(h.WallId);

        var result = await Controller(new TermsService(h.DbContextFactory, h.CurrentUser, kiosk)).Accept(default);

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.Null(await AcceptedAtAsync(h));
    }

    [Fact]
    public async Task Accept_AnswersUnauthorized_WhenNobodyIsSignedIn()
    {
        var terms = Substitute.For<ITermsService>();
        terms.AcceptAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new UnauthorizedAccessException());

        Assert.IsType<UnauthorizedResult>(await Controller(terms).Accept(default));
    }

    [Fact]
    public async Task TheAccountRead_ShowsTheTimestamp_OnceAgreed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await h.WithdrawOwnerTermsAsync();
        Guid keyId;
        await using (var db = h.CreateContext())
        {
            var key = ApnsTestData.AddDeviceKey(db, await db.Users.SingleAsync(u => u.Id == h.Owner.Id));
            await db.SaveChangesAsync();
            keyId = key.Id;
        }

        var before = await ReadAccountAsync(h, keyId);
        await Controller(new TermsService(h.DbContextFactory, h.CurrentUser)).Accept(default);
        var after = await ReadAccountAsync(h, keyId);

        Assert.Null(before.TermsAcceptedAt);
        Assert.NotNull(after.TermsAcceptedAt);
        Assert.Equal(await AcceptedAtAsync(h), after.TermsAcceptedAt);
    }

    private static async Task<MeAccountResponse> ReadAccountAsync(WallTestHarness h, Guid keyId)
    {
        var controller = new MeAccountController(
            h.RootContextFactory,
            Substitute.For<IApiKeyService>(),
            MeProfileControllerTests.RealCurrentUser(h, h.Owner),
            new TopLoggerSettings())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device(keyId) },
            },
        };
        var ok = Assert.IsType<OkObjectResult>(await controller.GetAccount(default));
        return Assert.IsType<MeAccountResponse>(ok.Value);
    }

    private static MeTermsController Controller(ITermsService terms) =>
        new(terms) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };

    private static async Task<DateTimeOffset?> AcceptedAtAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.Users.IgnoreQueryFilters().Where(u => u.Id == h.Owner.Id).Select(u => u.TermsAcceptedAt).FirstAsync();
    }
}
