// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.AppleWeb;

/// <summary>Which of Apple's refresh tokens are kept: only those of an Apple ID linked to an account, encrypted.</summary>
public sealed class AppleGrantKeepingTests : IDisposable
{
    private const string Sub = "001.kept.sub";

    private readonly AppleAccountControllerBed bed = new();

    [Fact]
    public async Task ASignIn_KeepsItsToken_Encrypted_InPlaceOfTheOneBefore()
    {
        bed.Harness.NextRefreshToken = "refresh-1";
        await bed.AppleCallbackAsync(Sub);
        var first = Assert.Single(await GrantsAsync());
        bed.Harness.NextRefreshToken = "refresh-2";
        await bed.AppleCallbackAsync(Sub);

        var kept = Assert.Single(await GrantsAsync());
        Assert.Equal((first.Id, AppleWebTestKeys.ServicesId), (kept.Id, kept.ClientId));
        Assert.NotEqual(first.Protected, kept.Protected);
        Assert.DoesNotContain("refresh", kept.Protected, StringComparison.Ordinal);
        Assert.DoesNotContain(Sub, kept.Protected, StringComparison.Ordinal);
        await using var db = bed.Harness.Db.CreateDbContext();
        Assert.Equal((await db.AppleLinks.SingleAsync()).Id, kept.LinkId);
    }

    [Fact]
    public async Task ASignInWithoutAToken_LeavesTheOneBefore()
    {
        bed.Harness.NextRefreshToken = "refresh-1";
        await bed.AppleCallbackAsync(Sub);
        bed.Harness.NextRefreshToken = null;
        await bed.AppleCallbackAsync(Sub);

        Assert.Single(await GrantsAsync());
    }

    /// <summary>The account has another Apple ID: the link is refused, and the token of the refused one is not kept.</summary>
    [Fact]
    public async Task AnAppleIdThatIsLinkedToNoAccount_LeavesNothing()
    {
        var user = await bed.Harness.AddUserAsync("Ada");
        await bed.Harness.Links.LinkSubjectAsync(user.Id, "001.other");
        bed.SignedInAs(user);
        bed.Harness.NextRefreshToken = "refresh-1";
        var state = Guid.NewGuid().ToString();

        var (result, _) = await bed.AppleCallbackAsync(Sub, bed.LinkIntent(user.Id, state), state);

        Assert.Equal("/profile?link=apple_already", Assert.IsType<RedirectResult>(result).Url);
        Assert.Empty(await GrantsAsync());
    }

    [Fact]
    public async Task ALinkMadeOnTheWeb_KeepsItsToken()
    {
        var user = await bed.Harness.AddUserAsync("Ada");
        bed.SignedInAs(user);
        bed.Harness.NextRefreshToken = "refresh-1";
        var state = Guid.NewGuid().ToString();

        await bed.AppleCallbackAsync(Sub, bed.LinkIntent(user.Id, state), state);

        Assert.Single(await GrantsAsync());
    }

    /// <summary>An account linked long ago gets its token with the check before the deletion.</summary>
    [Fact]
    public async Task TheCheckBeforeADeletion_KeepsItsToken()
    {
        var user = await bed.Harness.AddUserAsync("Ada");
        await bed.Harness.Links.LinkSubjectAsync(user.Id, Sub);
        bed.SignedInAs(user);
        Assert.True(await bed.Harness.Kept.IsLeftToThePersonAsync(user.Id));
        bed.Harness.NextRefreshToken = "refresh-1";
        var state = Guid.NewGuid().ToString();

        await bed.AppleCallbackAsync(Sub, bed.ReauthIntent(user.Id, state), state);

        Assert.Single(await GrantsAsync());
        Assert.False(await bed.Harness.Kept.IsLeftToThePersonAsync(user.Id));
    }

    [Fact]
    public async Task ALinkMadeInTheApp_IsLeftToThePerson_UntilTheAppsOwnTokenIsKept()
    {
        var user = await bed.Harness.AddUserAsync("Ada");
        await using (var db = bed.Harness.Db.CreateDbContext())
        {
            db.AppleLinks.Add(new AppleLink { UserId = user.Id, Subject = Sub, LinkedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }

        await bed.Harness.Kept.KeepAsync(Sub, AppleWebTestKeys.ServicesId, "web");
        Assert.True(await bed.Harness.Kept.IsLeftToThePersonAsync(user.Id));
        await bed.Harness.Kept.KeepAsync(Sub, AppleSignInSettings.IosBundleId, "app");
        Assert.False(await bed.Harness.Kept.IsLeftToThePersonAsync(user.Id));
        Assert.False(await bed.Harness.Kept.IsLeftToThePersonAsync(Guid.NewGuid()));
    }

    public void Dispose() => bed.Dispose();

    private async Task<List<AppleGrant>> GrantsAsync()
    {
        await using var db = bed.Harness.Db.CreateDbContext();
        return await db.AppleGrants.AsNoTracking().ToListAsync();
    }
}
