// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>Changing the e-mail address: who has to show what, and what the change does.</summary>
public sealed partial class RecoveryEmailTests : IDisposable
{
    private const string Password = "correct-horse-1";
    private const string Old = "old@example.test";
    private const string New = "new@example.test";

    private readonly WallTestHarness h = new();
    private readonly IEmailSender mail = Substitute.For<IEmailSender>();
    private readonly AccountReauthTicketStore tickets = new();
    private readonly AccountReauthThrottle throttle = new();
    private readonly IKioskContext kiosk = Substitute.For<IKioskContext>();
    private readonly EphemeralDataProtectionProvider protection = new();
    private AccountReauthService? reauth;

    public RecoveryEmailTests() => mail.IsConfigured.Returns(true);

    [Theory]
    [InlineData(null, false)]
    [InlineData("not-the-password", false)]
    [InlineData(Password, true)]
    public async Task APassword_IsAskedForBeforeAnythingIsSent(string? password, bool sent)
    {
        var user = await AddUserAsync(withPassword: true);
        var service = Service();

        Assert.Equal(OwnerProof.Password, await service.NeededProofAsync());
        var result = await service.StartAsync(New, password, null);

        Assert.Equal(sent ? RecoveryEmailResult.CodeSent : password is null ? RecoveryEmailResult.ProofMissing : RecoveryEmailResult.NotProven, result);
        Assert.Equal(sent, CodeSentTo(New) is not null);
        Assert.Equal(Old, (await ReloadAsync(user)).Email);
    }

    [Fact]
    public async Task TheChange_IsStored_UsesUpResetCodes_AndTellsTheOldAddress()
    {
        var user = await AddUserAsync(withPassword: true);
        await AddResetCodeAsync(user);
        var service = Service();
        await service.StartAsync(" New@Example.test ", Password, null);
        await mail.DidNotReceive().SendAsync(Old, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());

        Assert.Equal(RecoveryEmailResult.Saved, await service.ConfirmAsync(CodeSentTo(New)!));

        var stored = await ReloadAsync(user);
        Assert.Equal((New, true), (stored.Email, stored.EmailVerified));
        await using var db = h.CreateContext();
        Assert.False(await db.EmailVerificationCodes.AnyAsync(c => c.UserId == user.Id && c.ConsumedUtc == null));
        await mail.Received(1).SendAsync(Old, "Your Blocwerk e-mail address was changed", Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        Assert.Equal(OwnerProof.Password, await service.NeededProofAsync());
    }

    [Fact]
    public async Task AMailToTheOldAddressThatFails_TakesNothingBack()
    {
        var user = await AddUserAsync(withPassword: true);
        mail.SendAsync(Old, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("no route")));
        var service = Service();
        await service.StartAsync(New, Password, null);

        Assert.Equal(RecoveryEmailResult.Saved, await service.ConfirmAsync(CodeSentTo(New)!));
        Assert.Equal(New, (await ReloadAsync(user)).Email);
    }

    /// <summary>A fresh sign-in with a linked login does not stand in for the password: an open session can link one.</summary>
    [Fact]
    public async Task ALinkedLogin_DoesNotReplaceThePassword()
    {
        var user = await AddUserAsync(withPassword: true);
        var service = Service();
        Assert.True(await reauth!.RedeemProviderReauthAsync(tickets.Issue(user.Id)));

        Assert.Equal(RecoveryEmailResult.ProofMissing, await service.StartAsync(New, null, null));
        Assert.Null(CodeSentTo(New));
    }

    [Fact]
    public async Task WithTwoFactorOn_TheCodeIsAskedForToo()
    {
        var totp = new TotpService(protection);
        var secret = totp.GenerateSecret();
        await AddUserAsync(withPassword: true, totpSecret: totp.Protect(secret));
        var service = Service();
        var right = new OtpNet.Totp(OtpNet.Base32Encoding.ToBytes(secret)).ComputeTotp();

        Assert.Equal(RecoveryEmailResult.ProofMissing, await service.StartAsync(New, Password, null));
        Assert.Equal(RecoveryEmailResult.NotProven, await service.StartAsync(New, Password, right == "000000" ? "111111" : "000000"));
        Assert.Equal(RecoveryEmailResult.CodeSent, await service.StartAsync(New, Password, right));
    }

    [Fact]
    public async Task NothingEntered_IsNoWrongTry_ButFiveWrongOnesHaveToWait()
    {
        await AddUserAsync(withPassword: true);
        var service = Service();
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(RecoveryEmailResult.ProofMissing, await service.StartAsync(New, string.Empty, null));
        }

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(RecoveryEmailResult.NotProven, await service.StartAsync(New, "wrong", null));
        }

        Assert.Equal(RecoveryEmailResult.NotProven, await service.StartAsync(New, Password, null));
    }

    [Fact]
    public async Task TheConfirmedAddress_IsNoNewOne()
    {
        await AddUserAsync(withPassword: true);

        Assert.Equal(RecoveryEmailResult.Unchanged, await Service().StartAsync("Old@example.test", Password, null));
        Assert.Null(CodeSentTo(Old));
    }

    /// <summary>Begun by somebody else, finished after the owner set a new password: neither the proof nor the code counts.</summary>
    [Fact]
    public async Task ANewPassword_EndsAChangeThatWasBegunBefore()
    {
        var user = await AddUserAsync(withPassword: true);
        var service = Service();
        await service.StartAsync(New, Password, null);

        await new PasswordLoginService(h.DbContextFactory, new PasswordService()).ResetPasswordAsync(user.Id, "another-horse-2");

        Assert.Equal(RecoveryEmailResult.Expired, await service.ConfirmAsync(CodeSentTo(New)!));
        Assert.Equal(RecoveryEmailResult.ProofMissing, await service.StartAsync("third@example.test", null, null));
        Assert.Equal(Old, (await ReloadAsync(user)).Email);
    }

    [Fact]
    public async Task OneProof_CoversAnotherAddress_ButNotAnotherPage()
    {
        await AddUserAsync(withPassword: true);
        var service = Service();
        await service.StartAsync("typo@example.test", Password, null);

        Assert.Equal(RecoveryEmailResult.CodeSent, await service.StartAsync(New, null, null));
        Assert.Equal(RecoveryEmailResult.ProofMissing, await Service().StartAsync("third@example.test", null, null));

        // Only the page that sent the code can use it.
        Assert.Equal(RecoveryEmailResult.Expired, await Service().ConfirmAsync(CodeSentTo(New)!));
        Assert.Equal(RecoveryEmailResult.Saved, await service.ConfirmAsync(CodeSentTo(New)!));
    }

    [Fact]
    public async Task AnAccountWithoutAPasswordOrAnAddress_NeedsOnlyTheCode()
    {
        var user = await AddUserAsync(withPassword: false, email: null);
        var service = Service();

        Assert.Equal(OwnerProof.None, await service.NeededProofAsync());
        Assert.Equal(RecoveryEmailResult.CodeSent, await service.StartAsync(New, null, null));
        Assert.Equal(RecoveryEmailResult.Saved, await service.ConfirmAsync(CodeSentTo(New)!));
        Assert.Equal(New, (await ReloadAsync(user)).Email);
    }

    [Fact]
    public async Task AnAccountWithAnAddressButNoPassword_SetsThatFirst()
    {
        await AddUserAsync(withPassword: false);
        var service = Service();

        Assert.Equal(OwnerProof.MailedCode, await service.NeededProofAsync());
        Assert.Equal(RecoveryEmailResult.PasswordFirst, await service.StartAsync(New, "anything", null));
        Assert.Null(CodeSentTo(New));
    }

    /// <summary>Begun while the account had nothing to show; the owner has confirmed an address in another tab since.</summary>
    [Fact]
    public async Task AChangeBegunWithoutAProof_IsNotFinished_OnceTheAccountHasAnAddress()
    {
        var user = await AddUserAsync(withPassword: false, email: null);
        var service = Service();
        await service.StartAsync(New, null, null);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Email, Old).SetProperty(u => u.EmailVerified, true));
        }

        Assert.Equal(RecoveryEmailResult.Expired, await service.ConfirmAsync(CodeSentTo(New)!));
        Assert.Equal(Old, (await ReloadAsync(user)).Email);
    }

    [Fact]
    public async Task AnAddressOfAnotherAccount_IsNotTaken()
    {
        var user = await AddUserAsync(withPassword: true);
        await AddUserAsync(withPassword: false, email: New);
        h.ActingUser = user;
        var service = Service();
        await service.StartAsync(New, Password, null);

        Assert.Equal(RecoveryEmailResult.AddressTaken, await service.ConfirmAsync(CodeSentTo(New)!));
        Assert.Equal(Old, (await ReloadAsync(user)).Email);
    }

    [Fact]
    public async Task AWallTablet_ChangesNoAddress()
    {
        await AddUserAsync(withPassword: true);
        var service = Service();
        await service.StartAsync(New, Password, null);
        kiosk.IsKiosk.Returns(true);

        await Assert.ThrowsAsync<KioskRestrictedException>(() => service.StartAsync(New, Password, null));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => service.ConfirmAsync(CodeSentTo(New)!));
    }

    public void Dispose() => h.Dispose();

    [GeneratedRegex("[0-9]{6,8}")]
    private static partial Regex MailedDigits();

    // A new one of each is a new circuit.
    private RecoveryEmailService Service(ISignupCodeLimit? limit = null)
    {
        var passwords = new PasswordService();
        var totp = new TotpService(protection);
        reauth = new AccountReauthService(
            h.CurrentUser, h.DbContextFactory, passwords, totp, tickets, throttle, new BlocwerkSettings());
        var codes = new EmailVerificationService(h.DbContextFactory, passwords, mail, NullLogger<EmailVerificationService>.Instance, limit);
        return new RecoveryEmailService(
            h.CurrentUser, reauth, codes, mail, h.DbContextFactory, NullLogger<RecoveryEmailService>.Instance, kiosk);
    }

    private string? CodeSentTo(string address) => mail.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == nameof(IEmailSender.SendAsync) && (string?)c.GetArguments()[0] == address)
        .Select(c => MailedDigits().Match((string)c.GetArguments()[3]!).Value)
        .LastOrDefault();

    private async Task<User> AddUserAsync(bool withPassword, string? email = Old, string? totpSecret = null)
    {
        var user = new User
        {
            Identifier = $"climber__{Guid.NewGuid():N}",
            Email = email,
            EmailVerified = email is not null,
            LoginUsername = withPassword ? "anna" : null,
            PasswordHash = withPassword ? new PasswordService().Hash(Password) : null,
            TotpSecretProtected = totpSecret,
            TotpEnabled = totpSecret is not null,
        };
        await using var db = h.CreateContext();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        h.ActingUser = user;
        return user;
    }

    private async Task AddResetCodeAsync(User user)
    {
        await using var db = h.CreateContext();
        db.EmailVerificationCodes.Add(new EmailVerificationCode
        {
            Purpose = EmailVerificationPurpose.PasswordReset,
            Email = Old,
            CodeHash = "hash",
            UserId = user.Id,
            ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(10),
        });
        await db.SaveChangesAsync();
    }

    private async Task<User> ReloadAsync(User user)
    {
        await using var db = h.CreateContext();
        return await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
    }
}
