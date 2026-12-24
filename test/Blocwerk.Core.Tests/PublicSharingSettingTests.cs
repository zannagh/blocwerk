// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text.Json;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The account's switch "allow sharing my info on public walls": off for every account until its owner turns it on, kept
/// by the web's service call and the device route alike, out of reach for a signed-out caller, and weaker than the hidden
/// list and an erasure. Nothing shows people to visitors yet, so nothing but the setting's own code reads it.
/// </summary>
public sealed class PublicSharingSettingTests
{
    [Fact]
    public async Task TheSetting_IsOff_ForANewAccount_AndForOneThatExistedBefore()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using var db = h.CreateContext();

        Assert.False(new User { Identifier = "new@test" }.SharesInfoOnPublicWalls);
        Assert.False((await db.Users.SingleAsync(u => u.Id == h.Owner.Id)).SharesInfoOnPublicWalls);
        Assert.False(Body(await Controller(h, h.Owner).Get()).SharesInfoOnPublicWalls);

        // An account made before the column existed gets the column's default: the migration writes false, not null.
        var migration = File.ReadAllText(Directory
            .EnumerateFiles(Path.Combine(RepoRoot(), "src", "Blocwerk.Core", "Migrations"), "*_AddUserSharesInfoOnPublicWalls.cs").Single());
        Assert.Contains("nullable: false", migration, StringComparison.Ordinal);
        Assert.Contains("defaultValue: false", migration, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheDeviceRoute_ReadsAndWritesTheSetting_AndLeavesItAloneWhenNotSent()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var controller = Controller(h, h.Owner);

        var on = Body(await controller.Patch(Json("""{ "sharesInfoOnPublicWalls": true }""")));
        var untouched = Body(await controller.Patch(Json("""{ "gradeScale": "v" }""")));
        var read = Body(await Controller(h, h.Owner).Get());
        Assert.True(on.SharesInfoOnPublicWalls);
        Assert.True(untouched.SharesInfoOnPublicWalls);
        Assert.True(read.SharesInfoOnPublicWalls);
        Assert.True(await StoredAsync(h, h.Owner.Id));

        var off = Body(await controller.Patch(Json("""{ "sharesInfoOnPublicWalls": false }""")));
        Assert.False(off.SharesInfoOnPublicWalls);
        Assert.False(await StoredAsync(h, h.Owner.Id));
    }

    [Theory]
    [InlineData("""{ "sharesInfoOnPublicWalls": "yes" }""")]
    [InlineData("""{ "sharesInfoOnPublicWalls": 1 }""")]
    [InlineData("""{ "sharesInfoOnPublicWalls": null }""")]
    public async Task TheDeviceRoute_RefusesAnythingButTrueOrFalse_AndChangesNothing(string body)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);

        Assert.IsType<BadRequestObjectResult>(await Controller(h, h.Owner).Patch(Json(body)));
        Assert.False(await StoredAsync(h, h.Owner.Id));
    }

    [Fact]
    public async Task TheWebsServiceCall_RoundTrips_AndChangesOnlyTheCallersOwnAccount()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var other = await h.AddMemberAsync("other@test", WallRole.Member);
        var service = MeProfileControllerTests.RealCurrentUser(h, h.Owner);

        await service.SetSharesInfoOnPublicWallsAsync(true);

        Assert.True((await service.GetCurrentUserAsync()).SharesInfoOnPublicWalls);
        Assert.True(await StoredAsync(h, h.Owner.Id));
        Assert.False(await StoredAsync(h, other.Id));

        await service.SetSharesInfoOnPublicWallsAsync(false);
        Assert.False((await service.GetCurrentUserAsync()).SharesInfoOnPublicWalls);

        // Visitors have read the name beside the comments: switching off does not undo that.
        await using var db = h.CreateContext();
        Assert.Equal([h.Owner.Id], await db.Users.Where(u => u.SharedInfoBefore).Select(u => u.Id).ToListAsync());
    }

    [Fact]
    public async Task ASignedOutCaller_CanNeitherReadNorChangeTheSetting()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) });
        var nobody = new CurrentUserService(
            new BlocwerkSettings(),
            h.DbContextFactory,
            Substitute.For<IPasswordLoginService>(),
            Substitute.For<ITotpService>(),
            authenticationStateProvider: null,
            accessor: accessor);
        var controller = new MeProfileController(nobody, MeProfileControllerTests.Apple(h))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => nobody.SetSharesInfoOnPublicWallsAsync(true));
        Assert.IsType<UnauthorizedResult>(await controller.Get());
        Assert.IsType<UnauthorizedResult>(await controller.Patch(Json("""{ "sharesInfoOnPublicWalls": true }""")));
        Assert.False(await StoredAsync(h, h.Owner.Id));

        // And the route itself admits a linked device key only: nobody without one reaches the controller at all.
        Assert.NotNull(typeof(MeProfileController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.NotNull(typeof(MeProfileController).GetCustomAttribute<DeviceKeyOnlyAttribute>());
    }

    [Fact]
    public async Task Consent_NeedsTheSwitch_AndLosesToTheHiddenList_ASuspension_AnErasure_AndTheGhost()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var agreed = await AddAsync(h, "a@test", u => u.SharesInfoOnPublicWalls = true);
        var declined = await AddAsync(h, "b@test", _ => { });
        var erased = await AddAsync(h, "c@test", u => (u.SharesInfoOnPublicWalls, u.DeletedAt) = (true, DateTimeOffset.UtcNow));
        var suspended = await AddAsync(h, "d@test", u => (u.SharesInfoOnPublicWalls, u.SuspendedAt) = (true, DateTimeOffset.UtcNow));
        var hidden = await AddAsync(h, "e@test", u => u.SharesInfoOnPublicWalls = true);
        h.DbContextFactory.HiddenAccountIds = [hidden.Id];
        await using var db = h.CreateContext();

        // The Ghost row exists already; the switch is forced on it to prove it is ignored there.
        Assert.Equal(1, await db.Users.Where(u => u.Id == GhostUser.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SharesInfoOnPublicWalls, true)));

        var sharing = await PublicSharingConsent.SharingAsync(
            db, [agreed.Id, declined.Id, erased.Id, suspended.Id, hidden.Id, GhostUser.Id, Guid.NewGuid()]);

        Assert.Equal([agreed.Id], sharing);
        Assert.True(await PublicSharingConsent.SharesAsync(db, agreed.Id));
        Assert.False(await PublicSharingConsent.SharesAsync(db, suspended.Id));
    }

    [Fact]
    public async Task AHiddenAccount_IsNotShared_EvenWhenItIsTheViewer_OrTheContextShowsHiddenAccounts()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var hidden = await AddAsync(h, "hidden@test", u => u.SharesInfoOnPublicWalls = true);
        h.DbContextFactory.HiddenAccountIds = [hidden.Id];

        await using var asTheHiddenViewer = h.CreateContext();
        asTheHiddenViewer.CurrentUserId = hidden.Id;
        await using var showingHidden = h.CreateContext();
        showingHidden.ShowHiddenAccounts = true;

        Assert.False(asTheHiddenViewer.IsHiddenFromViewer(hidden));
        Assert.False(await PublicSharingConsent.SharesAsync(asTheHiddenViewer, hidden.Id));
        Assert.False(await PublicSharingConsent.SharesAsync(showingHidden, hidden.Id));
    }

    [Fact]
    public async Task Consent_RefusesAPublicOnlyContext_InsteadOfAnsweringNobody()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var agreed = await AddAsync(h, "a@test", u => u.SharesInfoOnPublicWalls = true);
        await using var publicOnly = new PublicOnlyDbContextFactory(h.RootContextFactory, Blocwerk.Core.Access.PublicWallsSwitch.On).CreateDbContext();

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => PublicSharingConsent.SharesAsync(publicOnly, agreed.Id));
        Assert.Contains("ordinary context", refusal.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => PublicSharingConsent.Sharing(publicOnly, publicOnly.Users));
        await Assert.ThrowsAsync<InvalidOperationException>(() => PublicSharingConsent.SharingAsync(publicOnly, [agreed.Id]));
    }

    [Fact]
    public async Task Consent_IsReadFromTheDatabase_SoAStaleUserObjectCannotKeepItOn()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var service = MeProfileControllerTests.RealCurrentUser(h, h.Owner);
        await service.SetSharesInfoOnPublicWallsAsync(true);
        var stale = await service.GetCurrentUserAsync();
        await using var db = h.CreateContext();
        Assert.True(await PublicSharingConsent.SharesAsync(db, h.Owner.Id));

        // Turned off elsewhere (another device): the object a long-lived reader still holds says true.
        await MeProfileControllerTests.RealCurrentUser(h, h.Owner).SetSharesInfoOnPublicWallsAsync(false);

        Assert.True(stale.SharesInfoOnPublicWalls);
        Assert.False(await PublicSharingConsent.SharesAsync(db, h.Owner.Id));
        Assert.DoesNotContain(
            typeof(PublicSharingConsent).GetMethods(BindingFlags.Public | BindingFlags.Static),
            m => m.GetParameters().Any(p => p.ParameterType == typeof(User)));
    }

    [Fact]
    public async Task AToggle_WritesAProfileRowForTheUsersOwnDevices_AndNobodyElse()
    {
        using var fixture = new SocialFeedFixture();
        await fixture.SeedAsync();

        await fixture.ChangeAsync<User>(u => u.Id == fixture.OwnerId, (u, _) => u.SharesInfoOnPublicWalls = true);

        var row = Assert.Single(await fixture.RowsAsync());
        Assert.Equal(FeedKinds.UserProfile, row.Kind);
        Assert.Equal((FeedAudience.User, (Guid?)fixture.OwnerId, (Guid?)null), (row.Audience, row.AudienceUserId, row.WallId));
    }

    [Fact]
    public async Task TheSwitch_IsNotFlipped_FromAKioskTablet_OrASessionSignedInWithAnApiKey()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        var keySession = Substitute.For<IApiKeySessionContext>();
        keySession.IsApiKeySession.Returns(true);

        await Assert.ThrowsAsync<KioskRestrictedException>(() => Service(h, kioskContext: kiosk).SetSharesInfoOnPublicWallsAsync(true));
        await Assert.ThrowsAsync<ApiKeySessionRestrictedException>(() => Service(h, apiKeySession: keySession).SetSharesInfoOnPublicWallsAsync(true));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => Service(h, kioskContext: kiosk).SetSharesInfoInGymsAsync(true));
        await Assert.ThrowsAsync<ApiKeySessionRestrictedException>(() => Service(h, apiKeySession: keySession).SetSharesInfoInGymsAsync(true));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => Service(h, kioskContext: kiosk).SetShownOnPublicWallsAsync(ShownAs.Name));
        await Assert.ThrowsAsync<ApiKeySessionRestrictedException>(() => Service(h, apiKeySession: keySession).SetShownOnPublicWallsAsync(ShownAs.Name));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => Service(h, kioskContext: kiosk).SetShownInGymsAsync(ShownAs.Name));
        await Assert.ThrowsAsync<ApiKeySessionRestrictedException>(() => Service(h, apiKeySession: keySession).SetShownInGymsAsync(ShownAs.Name));
        Assert.False(await StoredAsync(h, h.Owner.Id));
    }

    [Fact]
    public async Task AnErasure_ClearsTheSwitchOnTheTombstone()
    {
        using var harness = new WallTestHarness();
        var fixture = await DeletionFixture.CreateAsync(harness);
        await using (var db = harness.CreateContext())
        {
            await db.Users.Where(u => u.Id == fixture.LeaverId).ExecuteUpdateAsync(s => s.SetProperty(u => u.SharesInfoOnPublicWalls, true).SetProperty(u => u.SharedInfoBefore, true));
        }

        Assert.True(await fixture.Service.DeleteAsync(fixture.LeaverId));

        Assert.False(await StoredAsync(harness, fixture.LeaverId));
        await using var after = harness.CreateContext();
        Assert.False(await after.Users.AnyAsync(u => u.SharedInfoBefore));
    }

    [Fact]
    public void NothingReadsTheSetting_OutsideItsOwnCode()
    {
        // File, and the only lines of it that may name the setting. A new reader fails here until it goes through
        // PublicSharingConsent.
        var allowed = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["src/Blocwerk.Core/Entities/User.cs"] = ["public bool SharesInfoOnPublicWalls { get; set; }"],
            ["src/Blocwerk.Core/Public/PublicSharingConsent.cs"] = ["Showable(db, users).Where(u => u.SharesInfoOnPublicWalls && !u.HiddenOnPublicWalls);"],
            ["src/Blocwerk.Core/Abstractions/ICurrentUserService.cs"] = ["Task SetSharesInfoOnPublicWallsAsync(bool shares);"],
            ["src/Blocwerk.Authentication/Services/CurrentUserService.cs"] =
            [
                "public async Task SetSharesInfoOnPublicWallsAsync(bool shares)",
                "dbUser.SharedInfoBefore |= shares || dbUser.SharesInfoOnPublicWalls;", "dbUser.SharesInfoOnPublicWalls = shares;",
            ],
            ["src/Blocwerk.Authentication/Services/CurrentUserService.ShownAs.cs"] =
            [
                "dbUser.SharedInfoBefore |= answer == ShownAs.Name || dbUser.SharesInfoOnPublicWalls;",
                "dbUser.SharesInfoOnPublicWalls = answer == ShownAs.Name;",
            ],
            ["src/Blocwerk.Core/Public/OwnSharingAnswer.cs"] =
            [
                "public static ShownAs OnPublicWalls(User user) => Of(user.SharesInfoOnPublicWalls, user.HiddenOnPublicWalls, UnnamedOnPublicWalls(user));",
                "public static bool AllowsMadeUpOnPublicWalls(User user) => !user.SharedInfoBefore && !user.SharesInfoOnPublicWalls;",
            ],
            ["src/Blocwerk.Core/Services/AccountMergeService.Hidden.cs"] =
            [
                ".SetProperty(u => u.SharedInfoBefore, u => u.SharedInfoBefore || u.SharesInfoOnPublicWalls)",
                ".SetProperty(u => u.SharesInfoOnPublicWalls, false));",
            ],
            ["src/Blocwerk.Core/Capture/CaptureActingUser.cs"] = ["public Task SetSharesInfoOnPublicWallsAsync(bool shares) => throw NotSupported();"],
            ["src/Blocwerk.Web/State/RedetectActingUser.cs"] = ["public Task SetSharesInfoOnPublicWallsAsync(bool shares) => throw NotSupported();"],
            ["src/Blocwerk.Web/Endpoints/DevOwnerCurrentUserService.cs"] = ["public Task SetSharesInfoOnPublicWallsAsync(bool shares) => throw NotSupported();"],
            ["src/Blocwerk.Core/Feed/Social/UserProfileFeedMapper.cs"] = ["nameof(User.SharesInfoOnPublicWalls),"],
            ["src/Blocwerk.Core/Services/AccountDeletionService.Erase.cs"] = ["user.SharesInfoOnPublicWalls = false;"],
            ["src/Blocwerk.Web/Controllers/MeProfileResponse.cs"] = ["bool SharesInfoOnPublicWalls,", "user.SharesInfoOnPublicWalls,"],
            ["src/Blocwerk.Web/Controllers/MeProfileController.cs"] =
                ["if (patch.SharesInfoOnPublicWalls is { } shares)", "await currentUser.SetSharesInfoOnPublicWallsAsync(shares);"],
            ["src/Blocwerk.Web/Controllers/ProfilePatch.cs"] =
            [
                "bool? SharesInfoOnPublicWalls,", "? (patch with { SharesInfoOnPublicWalls = value.GetBoolean() }, null)",
                "var both = patch is { SharesInfoOnPublicWalls: not null, ShownOnPublicWalls: not null }",
            ],
        };
        Assert.Empty(OtherLinesNaming("SharesInfoOnPublicWalls", allowed));
    }

    /// <summary>The lines of the source that name a sharing setting and are not allowed to.</summary>
    internal static List<string> OtherLinesNaming(string setting, IReadOnlyDictionary<string, string[]> allowed)
    {
        var root = RepoRoot();
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !InFolder(f, "Migrations") && !InFolder(f, "obj") && !InFolder(f, "bin")))
        {
            var relative = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
            var lines = allowed.GetValueOrDefault(relative) ?? [];
            offenders.AddRange(File.ReadLines(file)
                .Select(l => l.Trim())
                .Where(l => l.Contains(setting, StringComparison.Ordinal) && !IsComment(l) && !lines.Contains(l))
                .Select(l => $"{relative}: {l}"));
        }

        return offenders;
    }

    /// <summary>What hides somebody is read by the two consents alone, too.</summary>
    [Theory]
    [InlineData("HiddenOnPublicWalls")]
    [InlineData("HiddenInGyms")]
    public void NothingReadsTheObjection_OutsideItsOwnCode(string setting)
    {
        string[] own =
        [
            "src/Blocwerk.Core/Entities/User.cs", "src/Blocwerk.Core/Public/PublicSharingConsent.cs", "src/Blocwerk.Core/Gyms/GymSharingConsent.cs",
            "src/Blocwerk.Core/Public/OwnSharingAnswer.cs", "src/Blocwerk.Core/Services/AccountMergeService.Hidden.cs",
            "src/Blocwerk.Core/Services/AccountDeletionService.Erase.cs", "src/Blocwerk.Core/Feed/Social/UserProfileFeedMapper.cs",
            "src/Blocwerk.Authentication/Services/CurrentUserService.cs", "src/Blocwerk.Authentication/Services/CurrentUserService.GymSharing.cs",
            "src/Blocwerk.Authentication/Services/CurrentUserService.ShownAs.cs",
        ];

        Assert.DoesNotContain(
            OtherLinesNaming(setting, new Dictionary<string, string[]>()), l => !own.Any(o => l.StartsWith(o + ":", StringComparison.Ordinal)));
    }

    internal static CurrentUserService Service(
        WallTestHarness h, IKioskContext? kioskContext = null, IApiKeySessionContext? apiKeySession = null)
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, "subject-" + h.Owner.Id),
                    new Claim(ClaimTypes.Name, h.Owner.DisplayName),
                    new Claim("uid", h.Owner.Id.ToString()),
                ],
                "Cookies")),
        });
        return new CurrentUserService(
            new BlocwerkSettings(),
            h.DbContextFactory,
            Substitute.For<IPasswordLoginService>(),
            Substitute.For<ITotpService>(),
            kioskContext: kioskContext,
            apiKeySession: apiKeySession,
            authenticationStateProvider: null,
            accessor: accessor);
    }

    private static bool InFolder(string file, string folder) =>
        file.Contains($"{Path.DirectorySeparatorChar}{folder}{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    private static bool IsComment(string line) =>
        line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith('*') || line.StartsWith("@*", StringComparison.Ordinal)
        || line.StartsWith("/*", StringComparison.Ordinal);

    private static async Task<User> AddAsync(WallTestHarness h, string identifier, Action<User> configure)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = identifier, DisplayName = identifier };
        configure(user);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static async Task<bool> StoredAsync(WallTestHarness h, Guid userId)
    {
        await using var db = h.CreateContext();
        return await db.Users.Where(u => u.Id == userId).Select(u => u.SharesInfoOnPublicWalls).SingleAsync();
    }

    private static MeProfileResponse Body(IActionResult result) =>
        Assert.IsType<MeProfileResponse>(Assert.IsType<OkObjectResult>(result).Value);

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static MeProfileController Controller(WallTestHarness h, User user) =>
        new(MeProfileControllerTests.RealCurrentUser(h, user), MeProfileControllerTests.Apple(h))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };

    private static string RepoRoot([CallerFilePath] string thisFile = "")
    {
        var dir = new FileInfo(thisFile).Directory;
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Blocwerk.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir.FullName;
    }
}
