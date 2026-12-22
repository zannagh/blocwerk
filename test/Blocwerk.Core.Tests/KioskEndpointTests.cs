using System.Security.Claims;
using Blocwerk.Authentication.Kiosk;
using Blocwerk.Authentication.Providers;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The three kiosk endpoints, exercised end to end against a real database: registering a tablet,
/// picking a consenting member, and releasing the session.
/// </summary>
public class KioskEndpointTests
{
    [Fact]
    public async Task Register_WithAValidKioskKey_RegistersTheDeviceToThatWall()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();

        var result = await fixture.Controller.Register(token);

        Assert.Equal($"/walls/{fixture.Harness.WallId}", Assert.IsType<LocalRedirectResult>(result).Url);
        Assert.Equal(fixture.Harness.WallId, fixture.ReadWrittenRegistration()?.WallId);
    }

    [Theory]
    [InlineData(KeyKind.Unknown)]
    [InlineData(KeyKind.Revoked)]
    [InlineData(KeyKind.Expired)]
    [InlineData(KeyKind.WallScoped)]
    [InlineData(KeyKind.UserScoped)]
    [InlineData(KeyKind.Empty)]
    public async Task Register_RefusesAnythingThatIsNotALiveKioskKey(KeyKind kind)
    {
        using var fixture = await KioskFixture.CreateAsync();
        var token = await fixture.BuildTokenAsync(kind);

        var result = await fixture.Controller.Register(token);

        // One generic failure for every reason, and above all: no device registration is written.
        Assert.Equal("/oauth-select?kerror=1", Assert.IsType<RedirectResult>(result).Url);
        Assert.Null(fixture.ReadWrittenRegistration());
    }

    [Fact]
    public async Task Register_IsThrottledAfterRepeatedBadKeys()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, good) = await fixture.CreateKioskKeyAsync();

        for (var attempt = 0; attempt < KioskThrottleRegistry.MaxAttempts; attempt++)
        {
            await fixture.Controller.Register("bwk_" + new string('a', 64));
        }

        // Even the RIGHT key is refused while the throttle is closed, so guessing cannot be resumed
        // by getting lucky on the next try.
        await fixture.Controller.Register(good);
        Assert.Null(fixture.ReadWrittenRegistration());
    }

    [Fact]
    public async Task ActAs_RequiresAValidDeviceRegistration()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var member = await fixture.AddConsentingMemberAsync("member@test", pin: null);

        // No device cookie at all.
        Assert.IsType<ForbidResult>(await fixture.Controller.ActAs(member.Id, null));

        // A cookie whose key has since been revoked: refused, and the registration is torn up.
        var (key, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);
        await fixture.Harness.ApiKeyService.RevokeAsync(key.Id, fixture.Harness.Owner.Id);

        Assert.IsType<ForbidResult>(await fixture.Controller.ActAs(member.Id, null));
        Assert.False(fixture.HasDeviceCookie());
    }

    [Fact]
    public async Task ActAs_RefusesAMemberWhoNeverConsented()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);

        var member = await fixture.Harness.AddMemberAsync("silent@test", WallRole.Member);

        await fixture.AssertRefusedAsync(member.Id, pin: null);
    }

    [Fact]
    public async Task ActAs_RefusesAConsentingUserOfADifferentWall()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);

        // Consenting, with a PIN, but on a wall this tablet is not registered to. The wall id used
        // for the check comes from the device cookie, so naming the user is not enough.
        var stranger = await fixture.AddConsentingMemberOnOtherWallAsync("stranger@test", pin: "4321");

        await fixture.AssertRefusedAsync(stranger.Id, pin: "4321");
    }

    [Fact]
    public async Task ActAs_RefusesTheWrongPin_AndAcceptsTheRightOne()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (key, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);

        var member = await fixture.AddConsentingMemberAsync("pinned@test", pin: "2468");

        await fixture.AssertRefusedAsync(member.Id, pin: "1357");
        await fixture.AssertRefusedAsync(member.Id, pin: null);

        var result = await fixture.Controller.ActAs(member.Id, "2468");

        Assert.Equal($"/walls/{fixture.Harness.WallId}", Assert.IsType<LocalRedirectResult>(result).Url);
        Assert.NotNull(fixture.SignedInPrincipal);
        Assert.Equal(member.Id.ToString(), fixture.SignedInPrincipal!.FindFirst("uid")?.Value);
        Assert.Equal(key.Id.ToString(), fixture.SignedInPrincipal.FindFirst(KioskClaims.KeyId)?.Value);
        Assert.Equal(fixture.Harness.WallId.ToString(), fixture.SignedInPrincipal.FindFirst(KioskClaims.WallId)?.Value);
        Assert.NotNull(fixture.SignedInPrincipal.ReadLastSeen());
    }

    [Fact]
    public async Task ActAs_AcceptsAConsentingUserWithNoPin_OnAnEmptyPin()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);

        var member = await fixture.AddConsentingMemberAsync("onetap@test", pin: null);

        Assert.IsType<LocalRedirectResult>(await fixture.Controller.ActAs(member.Id, string.Empty));
        Assert.Equal(member.Id.ToString(), fixture.SignedInPrincipal?.FindFirst("uid")?.Value);
    }

    [Fact]
    public async Task ActAs_IssuesAThirtyMinuteNonPersistentTicket()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);
        var member = await fixture.AddConsentingMemberAsync("timed@test", pin: null);

        await fixture.Controller.ActAs(member.Id, null);

        var properties = fixture.SignInProperties;
        Assert.NotNull(properties);
        Assert.False(properties!.IsPersistent);
        Assert.True(properties.AllowRefresh);
        Assert.NotNull(properties.ExpiresUtc);

        var window = properties.ExpiresUtc!.Value - DateTimeOffset.UtcNow;
        Assert.InRange(window, TimeSpan.FromMinutes(29), TimeSpan.FromMinutes(30));
    }

    [Fact]
    public async Task ActAs_IsThrottledAfterRepeatedWrongPins()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);
        var member = await fixture.AddConsentingMemberAsync("guessed@test", pin: "2468");

        for (var attempt = 0; attempt < KioskThrottleRegistry.MaxAttempts; attempt++)
        {
            await fixture.Controller.ActAs(member.Id, "0000");
        }

        // The correct PIN is refused too while the throttle is closed.
        await fixture.Controller.ActAs(member.Id, "2468");
        Assert.Null(fixture.SignedInPrincipal);
    }

    [Fact]
    public async Task ActAs_LogsAPendingAscentForThePickedMemberAndLandsOnTheBoulder()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);
        var member = await fixture.AddConsentingMemberAsync("pending@test", pin: null);
        var boulder = await fixture.CreateBoulderAsync("Pending Problem");

        var result = await fixture.Controller.ActAs(member.Id, null, boulder.Id, "Send", member.Id);

        Assert.Equal(
            $"/walls/{fixture.Harness.WallId}/boulders/{boulder.Id}",
            Assert.IsType<LocalRedirectResult>(result).Url);

        // The whole point of the feature: the ascent belongs to the person who was picked, not to
        // whoever the tablet happened to resolve to. Resolved through the real identity chain, so
        // this fails if the attribution ever regresses to the wall owner.
        var attempt = Assert.Single(await fixture.Harness.AttemptService.GetAttemptsForBoulderAsync(boulder.Id));
        Assert.Equal(member.Id, attempt.UserId);
        Assert.NotEqual(fixture.Harness.Owner.Id, attempt.UserId);
        Assert.Equal(AttemptType.Send, attempt.Type);
    }

    [Fact]
    public async Task ActAs_LogsTheLapsOfACircuit()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);
        var member = await fixture.AddConsentingMemberAsync("laps@test", pin: null);
        var boulder = await fixture.CreateBoulderAsync("Round the wall");
        await using (var db = fixture.Harness.CreateContext())
        {
            db.Boulders.Single(b => b.Id == boulder.Id).LapGrades = ["6A", "6B"];
            await db.SaveChangesAsync();
        }

        await fixture.Controller.ActAs(member.Id, null, boulder.Id, "Send", member.Id, pendingLaps: 3);

        var attempt = Assert.Single(await fixture.Harness.AttemptService.GetAttemptsForBoulderAsync(boulder.Id));
        Assert.Equal((member.Id, AttemptType.Send, 3), (attempt.UserId, attempt.Type, attempt.Laps));
    }

    [Fact]
    public async Task ActAs_DropsAPendingAscentPickedForSomebodyElse()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);
        var alice = await fixture.AddConsentingMemberAsync("alice@test", pin: null);
        var bob = await fixture.AddConsentingMemberAsync("bob@test", pin: null);
        var boulder = await fixture.CreateBoulderAsync("Contested Problem");

        // Alice tapped Send and never got through; Bob picks himself while her pending action is
        // still riding the URL. It must NOT become his send.
        var result = await fixture.Controller.ActAs(bob.Id, null, boulder.Id, "Send", alice.Id);

        Assert.Equal($"/walls/{fixture.Harness.WallId}", Assert.IsType<LocalRedirectResult>(result).Url);
        Assert.NotNull(fixture.SignedInPrincipal);
        Assert.Empty(await fixture.Harness.AttemptService.GetAttemptsForBoulderAsync(boulder.Id));
    }

    [Fact]
    public async Task ActAs_DropsAPendingAscentThatNamesNobody()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);
        var member = await fixture.AddConsentingMemberAsync("nameless@test", pin: null);
        var boulder = await fixture.CreateBoulderAsync("Unclaimed Problem");

        // No intended user: there is no honest "whoever signed in" fallback, so it is dropped.
        var result = await fixture.Controller.ActAs(member.Id, null, boulder.Id, "Send", pendingUserId: null);

        Assert.Equal($"/walls/{fixture.Harness.WallId}", Assert.IsType<LocalRedirectResult>(result).Url);
        Assert.Empty(await fixture.Harness.AttemptService.GetAttemptsForBoulderAsync(boulder.Id));
    }

    [Fact]
    public async Task ActAs_LogsAPendingAscentOnlyOnceWhenThePostIsReplayed()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);
        var member = await fixture.AddConsentingMemberAsync("double@test", pin: null);
        var boulder = await fixture.CreateBoulderAsync("Double Tapped");

        await fixture.Controller.ActAs(member.Id, null, boulder.Id, "Send", member.Id);
        await fixture.Controller.ActAs(member.Id, null, boulder.Id, "Send", member.Id);

        // Same boulder, member, type and time bucket derive the same clientRequestId, so the second
        // POST returns the stored attempt instead of logging a second one.
        Assert.Single(await fixture.Harness.AttemptService.GetAttemptsForBoulderAsync(boulder.Id));
    }

    [Fact]
    public async Task ActAs_DropsAPendingAscentOnABoulderOfAnotherWall()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);
        var member = await fixture.AddConsentingMemberAsync("elsewhere@test", pin: null);

        // Readable by the acting user, but not on the wall in the device cookie: the wall a tablet
        // may log against is that one and no other.
        var foreignBoulderId = await fixture.CreateBoulderOnOtherWallAsync();

        var result = await fixture.Controller.ActAs(member.Id, null, foreignBoulderId, "Send", member.Id);

        // The sign-in still succeeds; only the pending action is dropped.
        Assert.Equal($"/walls/{fixture.Harness.WallId}", Assert.IsType<LocalRedirectResult>(result).Url);
        Assert.NotNull(fixture.SignedInPrincipal);
        Assert.Empty(await fixture.Harness.AttemptService.GetAttemptsForBoulderAsync(foreignBoulderId));
    }

    [Fact]
    public async Task ActAs_DropsAPendingAscentWithAnUnknownTypeOrADraft()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);
        var member = await fixture.AddConsentingMemberAsync("bogus@test", pin: null);
        var boulder = await fixture.CreateBoulderAsync("Real Problem");
        var draft = await fixture.CreateBoulderAsync("Draft Problem", isDraft: true);

        var bogus = await fixture.Controller.ActAs(member.Id, null, boulder.Id, "Levitated", member.Id);
        Assert.Equal($"/walls/{fixture.Harness.WallId}", Assert.IsType<LocalRedirectResult>(bogus).Url);
        Assert.Empty(await fixture.Harness.AttemptService.GetAttemptsForBoulderAsync(boulder.Id));

        var drafted = await fixture.Controller.ActAs(member.Id, null, draft.Id, "Send", member.Id);
        Assert.Equal($"/walls/{fixture.Harness.WallId}", Assert.IsType<LocalRedirectResult>(drafted).Url);
        Assert.Empty(await fixture.Harness.AttemptService.GetAttemptsForBoulderAsync(draft.Id));
    }

    [Fact]
    public async Task Release_EndsTheSessionButLeavesTheTabletRegistered()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);

        var result = await fixture.Controller.Release();

        Assert.Equal($"/walls/{fixture.Harness.WallId}", Assert.IsType<LocalRedirectResult>(result).Url);
        Assert.True(fixture.SignedOut);
        Assert.True(fixture.HasDeviceCookie());
    }

    [Fact]
    public async Task Unregister_ClearsTheDeviceRegistration()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        await fixture.RegisterAsync(token);

        Assert.IsType<ContentResult>(await fixture.Controller.Unregister());
        Assert.False(fixture.HasDeviceCookie());
    }

    /// <summary>
    /// Only unregistering clears the tablet's HTTP cache, on a 200 page (WebKit ignores the header on a redirect).
    /// Registering, act-as and release keep it: every identity on the tablet shares the wall-pinned partition.
    /// </summary>
    [Fact]
    public async Task OnlyUnregister_ClearsTheHttpCache_OnA200Page()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (_, token) = await fixture.CreateKioskKeyAsync();
        var member = await fixture.AddConsentingMemberAsync("csd@test", pin: null);

        await fixture.RegisterAsync(token);
        Assert.False(HasClearSiteData(fixture));
        await fixture.Controller.ActAs(member.Id, null, null, null, null);
        Assert.False(HasClearSiteData(fixture));
        await fixture.Controller.Release();
        Assert.False(HasClearSiteData(fixture));

        var page = Assert.IsType<ContentResult>(await fixture.Controller.Unregister());
        Assert.Contains($"{Blocwerk.Authentication.Services.SignOutReason.MarkerCookie}=signed-out", fixture.Controller.Response.Headers.SetCookie.ToString());
        Assert.Equal(StatusCodes.Status200OK, page.StatusCode);
        Assert.True(HasClearSiteData(fixture));
        Assert.False(fixture.HasDeviceCookie());

        static bool HasClearSiteData(KioskFixture fixture) =>
            fixture.HttpContext.Response.Headers[SiteDataClearing.HeaderName].ToString() == SiteDataClearing.CacheOnly;
    }

    [Fact]
    public async Task CompletePairing_WritesTheDeviceRegistrationAndLandsOnTheWall()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (key, _) = await fixture.CreateKioskKeyAsync();

        // The tail of the pairing flow: an admin has already approved on some other device, and the
        // tablet now makes this one request on its OWN connection because a Blazor circuit has no
        // response to append a cookie to.
        var pairing = fixture.Pairings.Create()!;
        Assert.True(fixture.Pairings.TryApprove(pairing.Id, fixture.Harness.WallId, key.Id));

        var result = await fixture.Controller.CompletePairing(pairing.Id, pairing.ClaimTicket);

        Assert.Equal($"/walls/{fixture.Harness.WallId}", Assert.IsType<LocalRedirectResult>(result).Url);

        var registration = fixture.ReadWrittenRegistration();
        Assert.NotNull(registration);
        Assert.Equal(key.Id, registration.ApiKeyId);
        Assert.Equal(fixture.Harness.WallId, registration.WallId);
    }

    [Fact]
    public async Task CompletePairing_RefusesAKeyThatWasRevokedBetweenApprovalAndRedemption()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (key, _) = await fixture.CreateKioskKeyAsync();

        var pairing = fixture.Pairings.Create()!;
        Assert.True(fixture.Pairings.TryApprove(pairing.Id, fixture.Harness.WallId, key.Id));

        // An admin who approves and then thinks better of it. Without the re-check the tablet would
        // be handed a device cookie for a dead key and land on a wall page in a broken half-state —
        // Register has always re-read the key before writing the cookie, and this path must too.
        await fixture.Harness.ApiKeyService.RevokeAsync(key.Id, fixture.Harness.Owner.Id);

        AssertGenericPairingFailure(await fixture.Controller.CompletePairing(pairing.Id, pairing.ClaimTicket));
        Assert.False(fixture.HasDeviceCookie());
    }

    [Fact]
    public async Task CompletePairing_CannotBeReplayed()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (key, _) = await fixture.CreateKioskKeyAsync();

        var pairing = fixture.Pairings.Create()!;
        Assert.True(fixture.Pairings.TryApprove(pairing.Id, fixture.Harness.WallId, key.Id));

        Assert.IsType<LocalRedirectResult>(await fixture.Controller.CompletePairing(pairing.Id, pairing.ClaimTicket));

        // Redemption removes the entry inside a lock, so a resubmitted POST — or anything that
        // captured the body — gets the same nothing as an invented ticket.
        AssertGenericPairingFailure(await fixture.Controller.CompletePairing(pairing.Id, pairing.ClaimTicket));
    }

    [Fact]
    public async Task CompletePairing_RefusesAWrongTicketAnUnknownPairingAndAnUnapprovedOne()
    {
        using var fixture = await KioskFixture.CreateAsync();
        var (key, _) = await fixture.CreateKioskKeyAsync();

        var approved = fixture.Pairings.Create()!;
        Assert.True(fixture.Pairings.TryApprove(approved.Id, fixture.Harness.WallId, key.Id));

        // Somebody who watched the code being approved, but never held the tablet's claim ticket.
        AssertGenericPairingFailure(await fixture.Controller.CompletePairing(approved.Id, "not-the-ticket"));
        AssertGenericPairingFailure(await fixture.Controller.CompletePairing(approved.Id, null));
        AssertGenericPairingFailure(await fixture.Controller.CompletePairing(Guid.NewGuid(), approved.ClaimTicket));

        var pending = fixture.Pairings.Create()!;
        AssertGenericPairingFailure(await fixture.Controller.CompletePairing(pending.Id, pending.ClaimTicket));

        // None of that registered the device.
        Assert.False(fixture.HasDeviceCookie());

        // And the real tablet is still able to finish, so a failed guess is not a denial of service.
        Assert.IsType<LocalRedirectResult>(await fixture.Controller.CompletePairing(approved.Id, approved.ClaimTicket));
    }

    /// <summary>
    /// Every way a redemption can fail lands on the same place with the same marker: expired,
    /// unknown, unapproved, wrong ticket, already used. Nothing distinguishes them.
    /// </summary>
    private static void AssertGenericPairingFailure(IActionResult result)
    {
        Assert.Equal("/kiosk/pair?perror=1", Assert.IsType<LocalRedirectResult>(result).Url);
    }

    public enum KeyKind
    {
        Unknown,
        Revoked,
        Expired,
        WallScoped,
        UserScoped,
        Empty,
    }

    /// <summary>Wires a real <see cref="KioskController"/> onto the SQLite test harness.</summary>
    private sealed class KioskFixture : IDisposable
    {
        private readonly IDataProtectionProvider dataProtection = new EphemeralDataProtectionProvider();
        private KioskDeviceCookie deviceCookie = null!;

        public WallTestHarness Harness { get; private set; } = null!;

        public KioskController Controller { get; private set; } = null!;

        /// <summary>The pairing store the controller's completion endpoint redeems out of.</summary>
        public KioskPairingRegistry Pairings { get; } = new();

        public DefaultHttpContext HttpContext { get; private set; } = null!;

        public ClaimsPrincipal? SignedInPrincipal { get; private set; }

        public AuthenticationProperties? SignInProperties { get; private set; }

        public bool SignedOut { get; private set; }

        /// <summary>The provider the controller adopts the signed-in principal into.</summary>
        public CookieAuthenticationStateProvider StateProvider { get; private set; } = null!;

        /// <summary>
        /// The attempt service the pending-attempt path actually writes through — the one backed by
        /// a real CurrentUserService, so what it stores reflects real attribution.
        /// </summary>
        public IAttemptService ResolvedAttempts { get; private set; } = null!;

        public static async Task<KioskFixture> CreateAsync()
        {
            var fixture = new KioskFixture();
            fixture.Harness = new WallTestHarness();
            await fixture.Harness.SeedWallAsync();
            fixture.deviceCookie = new KioskDeviceCookie(fixture.dataProtection);

            var authentication = Substitute.For<IAuthenticationService>();
            authentication
                .SignInAsync(Arg.Any<HttpContext>(), Arg.Any<string>(), Arg.Any<ClaimsPrincipal>(), Arg.Any<AuthenticationProperties>())
                .Returns(callInfo =>
                {
                    fixture.SignedInPrincipal = callInfo.ArgAt<ClaimsPrincipal>(2);
                    fixture.SignInProperties = callInfo.ArgAt<AuthenticationProperties>(3);
                    return Task.CompletedTask;
                });
            authentication
                .SignOutAsync(Arg.Any<HttpContext>(), Arg.Any<string>(), Arg.Any<AuthenticationProperties>())
                .Returns(_ =>
                {
                    fixture.SignedOut = true;
                    return Task.CompletedTask;
                });

            var services = new ServiceCollection();
            services.AddSingleton(authentication);

            fixture.HttpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };

            var kioskContext = Substitute.For<IKioskContext>();
            kioskContext.IsKiosk.Returns(_ => fixture.HasDeviceCookie());

            // The pending-attempt collaborator is wired with a REAL identity chain, not the
            // harness's ICurrentUserService stub: a real CookieAuthenticationStateProvider and a
            // real CurrentUserService behind a real AttemptService. That is what makes attribution
            // observable — the attempt's UserId is whatever the "uid" claim on the principal the
            // controller signed in resolves to, exactly as in production. With the stub in place
            // every attempt would silently be credited to the harness's ActingUser (the wall owner)
            // and an attribution test could not fail.
            var accessor = Substitute.For<IHttpContextAccessor>();
            accessor.HttpContext.Returns(_ => fixture.HttpContext);

            fixture.StateProvider = new CookieAuthenticationStateProvider(accessor, fixture.dataProtection);
            var realCurrentUser = new CurrentUserService(
                new BlocwerkSettings(),
                fixture.Harness.DbContextFactory,
                Substitute.For<IPasswordLoginService>(),
                Substitute.For<ITotpService>(),
                fixture.StateProvider,
                accessor,
                kioskContext);

            fixture.ResolvedAttempts = new AttemptService(
                fixture.Harness.DbContextFactory,
                realCurrentUser,
                NullLogger<AttemptService>.Instance);

            var resolvedBoulders = new BoulderService(
                fixture.Harness.DbContextFactory,
                realCurrentUser,
                fixture.Harness.ActivityLog,
                NullLogger<BoulderService>.Instance,
                kioskContext);

            var pendingAttempts = new KioskPendingAttemptLogger(
                resolvedBoulders,
                fixture.ResolvedAttempts,
                fixture.StateProvider,
                NullLogger<KioskPendingAttemptLogger>.Instance);

            fixture.Controller = new KioskController(
                fixture.Harness.ApiKeyService,
                fixture.Harness.KioskService,
                fixture.Harness.CurrentUser,
                pendingAttempts,
                kioskContext,
                fixture.deviceCookie,
                new KioskKeyValidator(fixture.Harness.DbContextFactory),
                new KioskThrottleRegistry(),
                fixture.Pairings,
                NullLogger<KioskController>.Instance)
            {
                ControllerContext = new ControllerContext { HttpContext = fixture.HttpContext },
            };

            return fixture;
        }

        public Task<(ApiKey Key, string Token)> CreateKioskKeyAsync()
        {
            return Harness.ApiKeyService.CreateKioskKeyAsync(Harness.WallId, Harness.Owner.Id, "Tablet", null);
        }

        public async Task<string> BuildTokenAsync(KeyKind kind)
        {
            switch (kind)
            {
                case KeyKind.Unknown:
                    return "bwk_" + new string('0', 64);
                case KeyKind.Empty:
                    return string.Empty;
                case KeyKind.Revoked:
                    var (revoked, revokedToken) = await CreateKioskKeyAsync();
                    await Harness.ApiKeyService.RevokeAsync(revoked.Id, Harness.Owner.Id);
                    return revokedToken;
                case KeyKind.Expired:
                    var (_, expiredToken) = await Harness.ApiKeyService.CreateKioskKeyAsync(
                        Harness.WallId, Harness.Owner.Id, "Stale tablet", DateTimeOffset.UtcNow.AddMinutes(-1));
                    return expiredToken;
                case KeyKind.WallScoped:
                    var (_, wallToken) = await Harness.ApiKeyService.CreateWallKeyAsync(
                        Harness.WallId, Harness.Owner.Id, "Sensor", null);
                    return wallToken;
                default:
                    var (_, userToken) = await Harness.ApiKeyService.CreateUserKeyAsync(
                        Harness.Owner.Id, Harness.Owner.Id, "Personal", null);
                    return userToken;
            }
        }

        /// <summary>Registers the device and moves the resulting cookie onto the request.</summary>
        public async Task RegisterAsync(string token)
        {
            await Controller.Register(token);
            PromoteResponseCookieToRequest();
        }

        public async Task<User> AddConsentingMemberAsync(string identifier, string? pin)
        {
            var user = await Harness.AddMemberAsync(identifier, WallRole.Member);
            await ConsentAsync(user, Harness.WallId, pin);
            Harness.CurrentUser.GetUserByIdAsync(user.Id).Returns(user);
            return user;
        }

        public async Task<User> AddConsentingMemberOnOtherWallAsync(string identifier, string? pin)
        {
            var user = new User { Identifier = identifier, DisplayName = identifier };
            Guid otherWallId;

            await using (var db = Harness.CreateContext())
            {
                var wall = new Wall
                {
                    Name = "Other Wall",
                    OwnerId = Harness.Owner.Id,
                    Photo = [1],
                    PhotoContentType = "image/jpeg",
                };
                db.Walls.Add(wall);
                db.Users.Add(user);
                db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = user.Id, Role = WallRole.Member });
                await db.SaveChangesAsync();
                otherWallId = wall.Id;
            }

            await ConsentAsync(user, otherWallId, pin);
            Harness.CurrentUser.GetUserByIdAsync(user.Id).Returns(user);
            return user;
        }

        /// <summary>Publishes a boulder on the tablet's own wall, on the first seeded hold.</summary>
        public async Task<Boulder> CreateBoulderAsync(string name, bool isDraft = false)
        {
            Guid holdId;
            await using (var db = Harness.CreateContext())
            {
                holdId = (await db.Holds.Where(h => h.WallId == Harness.WallId).FirstAsync()).Id;
            }

            return await Harness.BoulderService.CreateBoulderAsync(
                Harness.WallId, name, null, [new BoulderHoldInput(holdId)], isDraft: isDraft);
        }

        /// <summary>
        /// A boulder on a DIFFERENT wall that the acting user can nonetheless read, so the test
        /// exercises the explicit wall comparison rather than the membership filter.
        /// </summary>
        public async Task<Guid> CreateBoulderOnOtherWallAsync()
        {
            await using var db = Harness.CreateContext();

            var wall = new Wall
            {
                Name = "Neighbour Wall",
                OwnerId = Harness.Owner.Id,
                Photo = [1],
                PhotoContentType = "image/jpeg",
            };
            db.Walls.Add(wall);
            db.WallMembers.Add(new WallMember
            {
                WallId = wall.Id,
                UserId = Harness.Owner.Id,
                Role = WallRole.Admin,
            });

            var boulder = new Boulder { WallId = wall.Id, Name = "Next Door", CreatedByUserId = Harness.Owner.Id };
            db.Boulders.Add(boulder);
            await db.SaveChangesAsync();
            return boulder.Id;
        }

        public async Task AssertRefusedAsync(Guid userId, string? pin)
        {
            SignedInPrincipal = null;

            var result = await Controller.ActAs(userId, pin);

            // Back to the pick that failed, so the numpad can simply be retyped. Still one generic
            // marker for every failure reason.
            Assert.Equal(
                $"/kiosk/users/{userId}?kiosk_pin_error=1",
                Assert.IsType<LocalRedirectResult>(result).Url);
            Assert.Null(SignedInPrincipal);
        }

        public KioskDeviceRegistration? ReadWrittenRegistration()
        {
            PromoteResponseCookieToRequest();
            return deviceCookie.Read(HttpContext);
        }

        public bool HasDeviceCookie()
        {
            PromoteResponseCookieToRequest();
            return deviceCookie.Read(HttpContext) is not null;
        }

        public void Dispose()
        {
            Harness.Dispose();
        }

        private async Task ConsentAsync(User user, Guid wallId, string? pin)
        {
            var previous = Harness.ActingUser;
            Harness.ActingUser = user;
            try
            {
                await Harness.KioskService.ConsentAsync(wallId, pin);
            }
            finally
            {
                Harness.ActingUser = previous;
            }
        }

        /// <summary>
        /// Mirrors what a browser does between two requests: whatever Set-Cookie the response carried
        /// becomes the next request's cookie. A deletion (empty value) clears it.
        /// </summary>
        private void PromoteResponseCookieToRequest()
        {
            foreach (var header in HttpContext.Response.Headers.SetCookie)
            {
                if (header is null || !header.StartsWith($"{KioskDeviceCookie.Name}=", StringComparison.Ordinal))
                {
                    continue;
                }

                var value = header[(KioskDeviceCookie.Name.Length + 1)..].Split(';')[0];
                HttpContext.Request.Headers.Cookie = string.IsNullOrEmpty(value)
                    ? string.Empty
                    : $"{KioskDeviceCookie.Name}={value}";
            }

            HttpContext.Response.Headers.Remove("Set-Cookie");
        }
    }
}
