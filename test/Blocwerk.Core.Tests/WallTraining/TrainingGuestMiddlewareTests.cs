// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Web.WallTraining;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Which page loads move a guest's photos to an account, and which keep the guest.</summary>
public sealed class TrainingGuestMiddlewareTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task TheFirstPageASignedInPersonOpens_TakesThePhotosOver_AndRemovesTheCookie()
    {
        using var s = await SeedAsync();
        var (visitor, id) = await UploadAsync(s);

        var http = await OpenAsync(s, visitor, "/", SignedIn(), Substitute.For<IKioskContext>());

        Assert.Equal(s.Trainer.Id, await OwnerAsync(id));
        Assert.Contains("expires=Thu, 01 Jan 1970", http.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public async Task ATablet_AndAKeysSession_TakeNothingOver()
    {
        using var s = await SeedAsync();
        var (visitor, id) = await UploadAsync(s);

        var tablet = await OpenAsync(s, visitor, "/", SignedIn(), TrainingScenario.Kiosk(h.WallId));
        var key = SignedIn(new Claim(ApiKeySessionClaims.AuthenticationMethod, ApiKeySessionClaims.ApiKeyMethod));
        var keyed = await OpenAsync(s, visitor, "/", key, Substitute.For<IKioskContext>());

        Assert.Null(await OwnerAsync(id));
        Assert.Empty(tablet.Response.Headers.SetCookie.ToString());
        Assert.Empty(keyed.Response.Headers.SetCookie.ToString());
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
        TrainingScenario s, FakeTrainingVisitor visitor, string path, ClaimsPrincipal user, IKioskContext kiosk)
    {
        var http = new DefaultHttpContext { User = user };
        http.Request.Method = HttpMethods.Get;
        http.Request.Path = path;
        http.Request.Headers.Accept = "text/html";
        http.Request.Headers.Cookie = $"{TrainingGuestCookie.Name}={visitor.Secret}";
        var services = new ServiceCollection().AddSingleton(h.CurrentUser).BuildServiceProvider();
        var middleware = new TrainingGuestMiddleware(_ => Task.CompletedTask, NullLogger<TrainingGuestMiddleware>.Instance);
        await middleware.InvokeAsync(http, s.Guests(), kiosk, services);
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
