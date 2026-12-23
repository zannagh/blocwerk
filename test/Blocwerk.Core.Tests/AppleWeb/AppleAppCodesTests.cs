// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.DeviceLinks;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.AppleWeb;

/// <summary>
/// The code the app sends beside its identity token: traded for the app's own token, kept only for the same Apple ID, and
/// never in the way of the sign-in it came with.
/// </summary>
public sealed class AppleAppCodesTests : IDisposable
{
    private const string Sub = "001.app.sub";
    private const string Nonce = "raw-nonce";
    private const string Code = "c0de-from-the-app";

    private readonly AppleWebHarness harness = new();

    [Fact]
    public async Task ACode_KeepsTheAppsToken_WhichIsWithdrawnAsTheApp_WhenTheLinkEnds()
    {
        var user = await LinkedInTheAppAsync();
        Assert.True(await harness.Kept.IsLeftToThePersonAsync(user.Id));
        AppleAnswers(Sub);

        await harness.AppCodes.KeepAsync(IdToken(Sub), Nonce, Code);

        Assert.Equal(AppleSignInSettings.IosBundleId, Assert.Single(await GrantsAsync()).ClientId);
        Assert.False(await harness.Kept.IsLeftToThePersonAsync(user.Id));

        await harness.Links.UnlinkAsync(user.Id);
        await harness.Withdrawal.RunAsync();
        harness.Clock.Advance(TimeSpan.FromHours(1));
        await harness.Withdrawal.RunAsync();
        Assert.Equal(("app-refresh", AppleSignInSettings.IosBundleId), Assert.Single(harness.Withdrawn));
    }

    [Fact]
    public async Task ACodeOfAnotherAppleId_KeepsNothing()
    {
        await LinkedInTheAppAsync();
        await harness.Links.LinkSubjectAsync((await harness.AddUserAsync("Eve")).Id, "001.other");
        AppleAnswers("001.other");

        await harness.AppCodes.KeepAsync(IdToken(Sub), Nonce, Code);

        Assert.Equal(1, harness.CodesTraded);
        Assert.Empty(await GrantsAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task WithoutACode_AppleIsNotAsked(string? code)
    {
        await LinkedInTheAppAsync();

        await harness.AppCodes.KeepAsync(IdToken(Sub), Nonce, code);

        Assert.Equal(0, harness.CodesTraded);
    }

    [Fact]
    public async Task AnAppleIdThatDidNotVerify_IsNotAskedAbout()
    {
        await harness.AppCodes.KeepAsync(IdToken(Sub), "another-nonce", Code);

        Assert.Equal(0, harness.CodesTraded);
    }

    /// <summary>Apple refuses the code, or takes it and says nothing: no token, no exception, and no secret in the log.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhenAppleRefusesOrIsSilent_NothingIsKept_AndTheLogNamesNoSecret(bool silent)
    {
        await LinkedInTheAppAsync();
        harness.NeverAnswers = silent;
        var identityToken = IdToken(Sub);

        await harness.AppCodes.KeepAsync(identityToken, Nonce, Code).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(1, harness.CodesTraded);
        Assert.Empty(await GrantsAsync());
        Assert.NotEmpty(harness.Log.Lines);
        Assert.All(harness.Log.Lines, line =>
        {
            Assert.DoesNotContain(Code, line.Text, StringComparison.Ordinal);
            Assert.DoesNotContain(identityToken, line.Text, StringComparison.Ordinal);
            Assert.DoesNotContain(Sub, line.Text, StringComparison.Ordinal);
        });
    }

    public void Dispose() => harness.Dispose();

    private string IdToken(string subject) => harness.Apple.IdToken(subject, DeviceLinkPkce.Hash(Nonce), AppleSignInSettings.IosBundleId);

    private void AppleAnswers(string subject)
    {
        harness.NextIdToken = IdToken(subject);
        harness.NextRefreshToken = "app-refresh";
    }

    private async Task<User> LinkedInTheAppAsync()
    {
        var user = await harness.AddUserAsync("Ada");
        await using var db = harness.Db.CreateDbContext();
        db.AppleLinks.Add(new AppleLink { UserId = user.Id, Subject = Sub, LinkedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        return user;
    }

    private async Task<List<AppleGrant>> GrantsAsync()
    {
        await using var db = harness.Db.CreateDbContext();
        return await db.AppleGrants.AsNoTracking().ToListAsync();
    }
}
