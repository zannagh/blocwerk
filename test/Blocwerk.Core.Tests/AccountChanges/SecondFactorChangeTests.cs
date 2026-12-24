// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.DevicePasswordSignIn;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>Two-factor and the current password on the account page, with two pages open at once.</summary>
public sealed class SecondFactorChangeTests : IDisposable
{
    private const string Password = "correct-horse-1";

    private readonly WallTestHarness h = new();
    private readonly EphemeralDataProtectionProvider protection = new();
    private readonly AccountReauthThrottle throttle = new();

    [Fact]
    public async Task APageFromBefore_CannotSetUpTwoFactorAgain_OnceItIsOn()
    {
        var id = await AddUserAsync();
        var (first, second) = (Page(id), Page(id));
        var enrolment = await first.BeginTotpEnrollmentAsync(Password);
        Assert.False((await second.GetCurrentUserAsync()).HasTotp);
        Assert.NotNull(await first.ConfirmTotpAsync(DevicePasswordSignInTestHost.CodeFor(enrolment.Secret)));
        var before = await ReloadAsync(id);

        await Assert.ThrowsAsync<TotpAlreadyOnException>(() => second.BeginTotpEnrollmentAsync(Password));

        var after = await ReloadAsync(id);
        Assert.Equal((true, before.TotpSecretProtected), (after.TotpEnabled, after.TotpSecretProtected));

        // The refused page knows the present state now.
        Assert.True((await second.GetCurrentUserAsync()).HasTotp);
    }

    [Fact]
    public async Task ASecondPagesPendingSetup_CannotTakeOver_OnceItIsOn()
    {
        var id = await AddUserAsync();
        var (first, second) = (Page(id), Page(id));
        await first.BeginTotpEnrollmentAsync(Password);
        var latest = await second.BeginTotpEnrollmentAsync(Password);
        Assert.NotNull(await second.ConfirmTotpAsync(DevicePasswordSignInTestHost.CodeFor(latest.Secret)));
        var before = await ReloadAsync(id);

        await Assert.ThrowsAsync<TotpAlreadyOnException>(() => first.ConfirmTotpAsync(DevicePasswordSignInTestHost.CodeFor(latest.Secret)));

        Assert.Equal(before.TotpSecretProtected, (await ReloadAsync(id)).TotpSecretProtected);
    }

    [Fact]
    public async Task AfterItWasSwitchedOffWithACode_ItCanBeSetUpAgain()
    {
        var id = await AddUserAsync();
        var page = Page(id);
        var first = await page.BeginTotpEnrollmentAsync(Password);
        await page.ConfirmTotpAsync(DevicePasswordSignInTestHost.CodeFor(first.Secret));

        Assert.True(await page.DisableTotpAsync(DevicePasswordSignInTestHost.CodeFor(first.Secret, next: true)));
        var second = await page.BeginTotpEnrollmentAsync(Password);

        Assert.NotNull(await page.ConfirmTotpAsync(DevicePasswordSignInTestHost.CodeFor(second.Secret)));
        Assert.True((await ReloadAsync(id)).TotpEnabled);
    }

    /// <summary>A used code switches nothing off, wherever it was used, and is no wrong try.</summary>
    [Fact]
    public async Task TheCodeThatSwitchedItOn_DoesNotSwitchItOff_AndTheNextOneDoes()
    {
        var id = await AddUserAsync();
        var page = Page(id);
        var enrolment = await page.BeginTotpEnrollmentAsync(Password);
        var code = DevicePasswordSignInTestHost.CodeFor(enrolment.Secret);
        await page.ConfirmTotpAsync(code);
        var before = await ReloadAsync(id);

        for (var i = 0; i < 6; i++)
        {
            await Assert.ThrowsAsync<UsedAuthenticatorCodeException>(() => page.DisableTotpAsync(code));
        }

        var after = await ReloadAsync(id);
        Assert.Equal((true, before.TotpSecretProtected, before.TotpLastUsedStep), (after.TotpEnabled, after.TotpSecretProtected, after.TotpLastUsedStep));
        Assert.True(await page.DisableTotpAsync(DevicePasswordSignInTestHost.CodeFor(enrolment.Secret, next: true)));
        after = await ReloadAsync(id);
        Assert.Equal((false, null, null), (after.TotpEnabled, after.TotpSecretProtected, after.TotpLastUsedStep));
    }

    [Fact]
    public async Task FiveWrongCodes_MakeSwitchingOffWait_AndTheSignInStaysOpen()
    {
        var id = await AddUserAsync();
        var page = Page(id);
        var enrolment = await page.BeginTotpEnrollmentAsync(Password);
        await page.ConfirmTotpAsync(DevicePasswordSignInTestHost.CodeFor(enrolment.Secret));
        for (var i = 0; i < 5; i++)
        {
            Assert.False(await page.DisableTotpAsync("000000"));
        }

        // A right password in between clears nothing, and another page counts with this one.
        await Passwords(id).SetAsync("anna", "another-horse-2", Password, DevicePasswordSignInTestHost.CodeFor(enrolment.Secret, next: true));
        var refusal = await Assert.ThrowsAsync<UserFacingException>(
            () => Page(id).DisableTotpAsync(DevicePasswordSignInTestHost.CodeFor(enrolment.Secret)));

        Assert.Contains("wait 15 minutes", refusal.Message);
        var user = await ReloadAsync(id);
        Assert.True(user.TotpEnabled);
        Assert.Equal((0, null), (user.FailedAuthCount, user.LockoutUntil));
    }

    /// <summary>Whoever switches it on with a device of their own shuts the owner's password out.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    public async Task SwitchingItOn_AsksForThePassword(string? password)
    {
        var id = await AddUserAsync();

        await Assert.ThrowsAsync<WrongCurrentPasswordException>(() => Page(id).BeginTotpEnrollmentAsync(password));

        Assert.Null((await ReloadAsync(id)).TotpSecretProtected);
    }

    [Fact]
    public async Task ANewPassword_AsksForTheCodeToo_WhileTwoFactorIsOn()
    {
        var id = await AddUserAsync();
        var enrolment = await Page(id).BeginTotpEnrollmentAsync(Password);
        await Page(id).ConfirmTotpAsync(DevicePasswordSignInTestHost.CodeFor(enrolment.Secret));

        // Without a code it is no wrong try, however often.
        for (var i = 0; i < 6; i++)
        {
            await Assert.ThrowsAsync<UserFacingException>(() => Passwords(id).SetAsync("anna", "another-horse-2", Password, null));
        }

        await Assert.ThrowsAsync<UserFacingException>(() => Passwords(id).SetAsync("anna", "another-horse-2", Password, "12"));
        Assert.True(await HasPasswordAsync(id, Password));
        await Passwords(id).SetAsync("anna", "another-horse-2", Password, DevicePasswordSignInTestHost.CodeFor(enrolment.Secret, next: true));

        Assert.True(await HasPasswordAsync(id, "another-horse-2"));
    }

    [Fact]
    public async Task FiveWrongCurrentPasswords_MakeANewOneWait_AndTheSignInStaysOpen()
    {
        var id = await AddUserAsync();
        for (var i = 0; i < 5; i++)
        {
            await Assert.ThrowsAsync<UserFacingException>(() => Passwords(id).SetAsync("anna", "another-horse-2", "wrong", null));
        }

        await Assert.ThrowsAsync<UserFacingException>(() => Passwords(id).SetAsync("anna", "another-horse-2", Password, null));

        Assert.True(await HasPasswordAsync(id, Password));
        var user = await ReloadAsync(id);
        Assert.Equal((0, null), (user.FailedAuthCount, user.LockoutUntil));
    }

    [Fact]
    public async Task FiveWrongCurrentPasswords_MakeSwitchingItOnWait()
    {
        var id = await AddUserAsync();
        for (var i = 0; i < 5; i++)
        {
            await Assert.ThrowsAsync<WrongCurrentPasswordException>(() => Page(id).BeginTotpEnrollmentAsync("wrong"));
        }

        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => Page(id).BeginTotpEnrollmentAsync(Password));

        Assert.Contains("wait 15 minutes", refusal.Message);
    }

    public void Dispose() => h.Dispose();

    // One service is one open page: it keeps the person as it first read them.
    private CurrentUserService Page(Guid userId)
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "anna"), new Claim(ClaimTypes.Name, "anna"), new Claim("uid", userId.ToString())], "Cookies")),
        });
        return new CurrentUserService(
            new BlocwerkSettings(),
            h.DbContextFactory,
            new PasswordLoginService(h.DbContextFactory, new PasswordService()),
            new TotpService(protection),
            accessor: accessor,
            throttle: throttle);
    }

    private OwnPasswordService Passwords(Guid userId)
    {
        var page = Page(userId);
        var reauth = new AccountReauthService(
            page, h.DbContextFactory, new PasswordService(), new TotpService(protection), new AccountReauthTicketStore(), throttle, new BlocwerkSettings());
        return new OwnPasswordService(
            page,
            reauth,
            Substitute.For<IEmailVerificationService>(),
            new PasswordLoginService(h.DbContextFactory, new PasswordService()),
            h.DbContextFactory);
    }

    private async Task<bool> HasPasswordAsync(Guid id, string password) =>
        new PasswordService().Verify((await ReloadAsync(id)).PasswordHash!, password);

    private async Task<Guid> AddUserAsync()
    {
        var user = new User { Identifier = $"local__{Guid.NewGuid():N}", LoginUsername = "anna", PasswordHash = new PasswordService().Hash(Password) };
        await using var db = h.CreateContext();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private async Task<User> ReloadAsync(Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Users.AsNoTracking().SingleAsync(u => u.Id == id);
    }
}
