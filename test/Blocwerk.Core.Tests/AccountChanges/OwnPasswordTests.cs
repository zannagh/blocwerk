// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>A first password on an account with a confirmed address goes through a code sent there; who may not set one at all.</summary>
public sealed class OwnPasswordTests : IDisposable
{
    private const string Address = "me@example.test";
    private const string Password = "correct-horse-1";

    private readonly WallTestHarness h = new();
    private readonly IEmailVerificationService codes = Substitute.For<IEmailVerificationService>();
    private readonly IKioskContext kiosk = Substitute.For<IKioskContext>();
    private readonly IApiKeySessionContext apiKey = Substitute.For<IApiKeySessionContext>();

    [Fact]
    public async Task TheRightCode_StoresThePassword_AndAWrongOneDoesNot()
    {
        var user = await AddUserAsync("anna", Address);
        Answer("111111", EmailVerificationStatus.Invalid, null);
        Answer("222222", EmailVerificationStatus.Success, Guid.NewGuid());
        Answer("333333", EmailVerificationStatus.Success, user.Id);

        await Assert.ThrowsAsync<UserFacingException>(() => Service().SetAsync("anna", Password, null, "111111"));
        await Assert.ThrowsAsync<UserFacingException>(() => Service().SetAsync("anna", Password, null, "222222"));
        Assert.False(await HasPasswordAsync(user));
        await Service().SetAsync("anna", Password, null, "333333");

        Assert.True(await HasPasswordAsync(user));
    }

    [Fact]
    public async Task ATakenName_DoesNotUseUpTheCode()
    {
        await AddUserAsync("taken", null, "taken");
        await AddUserAsync("anna", Address);

        await Assert.ThrowsAsync<UserFacingException>(() => Service().SetAsync("taken", Password, null, "333333"));

        await codes.DidNotReceiveWithAnyArgs().VerifyCodeAsync(default, default!, default!);
    }

    /// <summary>The page is from before the address was confirmed in another tab, so it has no field for the code.</summary>
    [Fact]
    public async Task WithoutTheCode_ItSaysWhatIsMissing()
    {
        var user = await AddUserAsync("anna", Address);

        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => Service().SetAsync("anna", Password, null, string.Empty));

        Assert.Contains("reload the page", refusal.Message);
        Assert.False(await HasPasswordAsync(user));
        await codes.DidNotReceiveWithAnyArgs().VerifyCodeAsync(default, default!, default!);
    }

    /// <summary>Whoever calls the write without having checked a code is refused there.</summary>
    [Fact]
    public async Task WithoutTheCode_TheWriteItselfRefuses()
    {
        var user = await AddUserAsync("anna", Address);
        var passwords = new PasswordLoginService(h.DbContextFactory, h.PasswordService);

        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => passwords.SetPasswordAsync(user.Id, "anna", Password, null));

        Assert.Contains("reload the page", refusal.Message);
        Assert.False(await HasPasswordAsync(user));
    }

    [Fact]
    public async Task ACodeForAnAccountThatHasAPasswordByNow_ChangesNothing()
    {
        var user = await AddUserAsync("anna", Address, "anna");
        Answer("333333", EmailVerificationStatus.Success, user.Id);

        await Assert.ThrowsAsync<UserFacingException>(() => Service().SetAsync("anna2", Password, null, "333333"));
        await Assert.ThrowsAsync<UserFacingException>(() => Service().SendCodeAsync());
    }

    [Fact]
    public async Task AWallTablet_SetsNoPassword()
    {
        await AddUserAsync("anna", Address);
        kiosk.IsKiosk.Returns(true);

        await Assert.ThrowsAsync<KioskRestrictedException>(() => Service().SendCodeAsync());
        await Assert.ThrowsAsync<KioskRestrictedException>(() => Service().SetAsync("anna", Password, null, "333333"));
    }

    [Fact]
    public async Task ASessionOfAnApiKey_SetsNoPassword()
    {
        await AddUserAsync("anna", null);
        apiKey.IsApiKeySession.Returns(true);

        await Assert.ThrowsAsync<ApiKeySessionRestrictedException>(() => Service().SetAsync("anna", Password, null, null));
    }

    public void Dispose() => h.Dispose();

    private void Answer(string code, EmailVerificationStatus status, Guid? user) =>
        codes.VerifyCodeAsync(EmailVerificationPurpose.PasswordReset, Address, code, Arg.Any<CancellationToken>()).Returns(new VerifyResult(status, user));

    private OwnPasswordService Service() =>
        new(h.CurrentUser, Substitute.For<IAccountReauthService>(), codes, new PasswordLoginService(h.DbContextFactory, h.PasswordService), h.DbContextFactory, kiosk, apiKey);

    private async Task<User> AddUserAsync(string name, string? address, string? username = null)
    {
        var user = new User
        {
            Identifier = $"{name}__{Guid.NewGuid():N}",
            Email = address,
            EmailVerified = address is not null,
            LoginUsername = username,
            PasswordHash = username is null ? null : "hash",
        };
        await using var db = h.CreateContext();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        h.ActingUser = user;
        return user;
    }

    private async Task<bool> HasPasswordAsync(User user)
    {
        await using var db = h.CreateContext();
        return await db.Users.AnyAsync(u => u.Id == user.Id && u.PasswordHash != null);
    }
}
