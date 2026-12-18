// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text.Json;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Public;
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
        var other = await h.AddMemberAsync("other@test", Blocwerk.Core.Enums.WallRole.Member);
        var service = MeProfileControllerTests.RealCurrentUser(h, h.Owner);

        await service.SetSharesInfoOnPublicWallsAsync(true);

        Assert.True((await service.GetCurrentUserAsync()).SharesInfoOnPublicWalls);
        Assert.True(await StoredAsync(h, h.Owner.Id));
        Assert.False(await StoredAsync(h, other.Id));

        await service.SetSharesInfoOnPublicWallsAsync(false);
        Assert.False((await service.GetCurrentUserAsync()).SharesInfoOnPublicWalls);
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
    public void Consent_NeedsTheSwitch_AndLosesToTheHiddenList_AnErasure_AndTheGhost()
    {
        var agreed = new User { Identifier = "a@test", SharesInfoOnPublicWalls = true };
        var declined = new User { Identifier = "b@test" };
        var erased = new User { Identifier = "c@test", SharesInfoOnPublicWalls = true, DeletedAt = DateTimeOffset.UtcNow };
        var ghost = new User { Id = GhostUser.Id, Identifier = "ghost", SharesInfoOnPublicWalls = true };

        Assert.True(PublicSharingConsent.Shares(agreed, listedAsHidden: false));
        Assert.False(PublicSharingConsent.Shares(agreed, listedAsHidden: true));
        Assert.False(PublicSharingConsent.Shares(declined, listedAsHidden: false));
        Assert.False(PublicSharingConsent.Shares(erased, listedAsHidden: false));
        Assert.False(PublicSharingConsent.Shares(ghost, listedAsHidden: false));
        Assert.False(PublicSharingConsent.Shares(null, listedAsHidden: false));
    }

    [Fact]
    public void NothingReadsTheSetting_OutsideItsOwnCode()
    {
        string[] allowed =
        [
            "src/Blocwerk.Core/Entities/User.cs",
            "src/Blocwerk.Core/Public/PublicSharingConsent.cs",
            "src/Blocwerk.Authentication/Services/CurrentUserService.cs",
            "src/Blocwerk.Web/Controllers/MeProfileResponse.cs",
            "src/Blocwerk.Web/Controllers/MeProfileController.cs",
            "src/Blocwerk.Web/Controllers/ProfilePatch.cs",
            "src/Blocwerk.Web/Components/Shared/ProfilePanes/ProfilePublicSharing.razor",
        ];
        var root = RepoRoot();
        var readers = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f).Contains("SharesInfoOnPublicWalls", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root, f).Replace(Path.DirectorySeparatorChar, '/'))
            .Where(f => !allowed.Contains(f))
            .Where(f => !f.EndsWith("CurrentUserService.cs", StringComparison.Ordinal) && !f.EndsWith("ActingUser.cs", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(readers);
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
