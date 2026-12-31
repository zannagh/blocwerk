// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Core.Abstractions;
using Blocwerk.Web.WallTraining;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What page loads do with the guest cookie.</summary>
public sealed class TrainingGuestMiddlewareTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task APageLoadOfASignedInPerson_MovesNothing_AndCountsAsAVisit()
    {
        using var s = await SeedAsync();
        var (visitor, id) = await UploadAsync(s);

        var http = await OpenAsync(s, visitor, "/wall-training", SignedIn(), Substitute.For<IKioskContext>());

        Assert.Null(await OwnerAsync(id));
        // The cookie is renewed: the thirty days count from the last visit, signed in or not.
        Assert.Contains(TrainingGuestCookie.Name, http.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public async Task ATablet_AVisitorLink_AndARequestWithCredentials_DoNothingWithTheCookie()
    {
        using var s = await SeedAsync();
        var (visitor, _) = await UploadAsync(s);
        await s.LastSeenAsync(TimeSpan.FromDays(31));
        var nobody = new ClaimsPrincipal(new ClaimsIdentity());
        var link = Substitute.For<IKioskContext>();
        link.VisitorExpiresAt.Returns(DateTimeOffset.UtcNow.AddHours(1));

        var tablet = await OpenAsync(s, visitor, "/wall-training", nobody, TrainingScenario.Kiosk(h.WallId));
        var linked = await OpenAsync(s, visitor, "/wall-training", nobody, link);
        var keyed = await OpenAsync(s, visitor, "/wall-training", nobody, Substitute.For<IKioskContext>(), authorization: "Bearer x");

        Assert.All([tablet, linked, keyed], c => Assert.Empty(c.Response.Headers.SetCookie.ToString()));
    }

    [Fact]
    public async Task NotMine_IsForgottenOnceNobodyIsSignedIn()
    {
        using var s = await SeedAsync();
        var (visitor, _) = await UploadAsync(s);
        var declined = $"; {TrainingGuestCookie.DeclinedName}=1";

        var still = await OpenAsync(s, visitor, "/", SignedIn(), Substitute.For<IKioskContext>(), declined);
        var after = await OpenAsync(s, visitor, "/", new ClaimsPrincipal(new ClaimsIdentity()), Substitute.For<IKioskContext>(), declined);

        Assert.Empty(still.Response.Headers.SetCookie.ToString());
        Assert.StartsWith($"{TrainingGuestCookie.DeclinedName}=;", after.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public async Task AVisitToWallTraining_RenewsTheCookie_AndAForgottenGuestsCookieGoes()
    {
        using var s = await SeedAsync();
        var (visitor, _) = await UploadAsync(s);
        var nobody = new ClaimsPrincipal(new ClaimsIdentity());

        var visit = await OpenAsync(s, visitor, "/wall-training", nobody, Substitute.For<IKioskContext>());
        await s.LastSeenAsync(TimeSpan.FromDays(31));
        var late = await OpenAsync(s, visitor, "/wall-training", nobody, Substitute.For<IKioskContext>());

        Assert.Contains($"max-age={30 * 24 * 60 * 60}", visit.Response.Headers.SetCookie.ToString());
        Assert.Contains("expires=Thu, 01 Jan 1970", late.Response.Headers.SetCookie.ToString());
    }

    private static ClaimsPrincipal SignedIn(params Claim[] more) => new(new ClaimsIdentity(more, "Cookies"));

    private static async Task<(FakeTrainingVisitor Visitor, Guid Id)> UploadAsync(TrainingScenario s)
    {
        var visitor = new FakeTrainingVisitor();
        return (visitor, await s.GuestProjects(visitor).CreateAsync(DrawnPhoto.Jpeg()));
    }

    private async Task<HttpContext> OpenAsync(
        TrainingScenario s,
        FakeTrainingVisitor visitor,
        string path,
        ClaimsPrincipal user,
        IKioskContext kiosk,
        string moreCookies = "",
        string? authorization = null)
    {
        var http = new DefaultHttpContext { User = user };
        http.Request.Method = HttpMethods.Get;
        http.Request.Path = path;
        http.Request.Headers.Accept = "text/html";
        http.Request.Headers.Cookie = $"{TrainingGuestCookie.Name}={visitor.Secret}{moreCookies}";
        if (authorization is not null)
        {
            http.Request.Headers.Authorization = authorization;
        }

        var middleware = new TrainingGuestMiddleware(_ => Task.CompletedTask);
        await middleware.InvokeAsync(http, s.Guests(), kiosk);
        return http;
    }

    private async Task<Guid?> OwnerAsync(Guid id)
    {
        await using var db = h.CreateContext();
        return await db.TrainingProjects.Where(p => p.Id == id).Select(p => p.OwnerUserId).SingleAsync();
    }

    private async Task<TrainingScenario> SeedAsync()
    {
        var s = await TrainingScenario.SeedAsync(h);
        s.Settings.Training.OpenToEverybody = true;
        return s;
    }
}
