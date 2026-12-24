// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.SecondFactor;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using OtpNet;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>An account with a password and two-factor on, and what asks it for a code.</summary>
internal sealed class TwoFactorAccount
{
    public const string Password = "correct-horse-1";

    private readonly WallTestHarness h;
    private readonly string secret;
    private readonly SecondFactorMail secondFactorMail;

    private TwoFactorAccount(WallTestHarness h, User user, string secret, ITotpService totp, ILoginLockoutService lockout)
    {
        (this.h, User, this.secret, Totp) = (h, user, secret, totp);
        var passwords = new PasswordService();
        var logins = new PasswordLoginService(h.DbContextFactory, passwords);
        Mail.IsConfigured.Returns(true);
        secondFactorMail = new SecondFactorMail(Mail, NullLogger<SecondFactorMail>.Instance);
        var codes = new EmailVerificationService(h.DbContextFactory, passwords, Mail, NullLogger<EmailVerificationService>.Instance);
        Reauth = new AccountReauthService(h.CurrentUser, h.DbContextFactory, passwords, totp, new AccountReauthTicketStore(), Throttle, new BlocwerkSettings());
        OwnPassword = new OwnPasswordService(h.CurrentUser, Reauth, codes, logins, h.DbContextFactory);
        Address = new RecoveryEmailService(h.CurrentUser, Reauth, codes, Mail, h.DbContextFactory, NullLogger<RecoveryEmailService>.Instance);
        SignIn = new PasswordCredentialCheck(logins, passwords, lockout, totp, h.DbContextFactory, secondFactorMail);
        RecoveryCodes = new RecoveryCodeService(h.CurrentUser, Reauth, h.DbContextFactory, secondFactorMail);
    }

    public User User { get; }

    public ITotpService Totp { get; }

    public AccountReauthThrottle Throttle { get; } = new();

    public IEmailSender Mail { get; } = Substitute.For<IEmailSender>();

    public AccountReauthService Reauth { get; }

    public OwnPasswordService OwnPassword { get; }

    public RecoveryEmailService Address { get; }

    public PasswordCredentialCheck SignIn { get; }

    public RecoveryCodeService RecoveryCodes { get; }

    public static async Task<TwoFactorAccount> AddAsync(
        WallTestHarness h, Func<ITotpService, ITotpService>? wrap = null, ILoginLockoutService? lockout = null)
    {
        var totp = new TotpService(new EphemeralDataProtectionProvider());
        var secret = totp.GenerateSecret();
        var user = new User
        {
            Identifier = $"local__{Guid.NewGuid():N}",
            LoginUsername = "anna",
            Email = "anna@example.test",
            EmailVerified = true,
            PasswordHash = new PasswordService().Hash(Password),
            TotpEnabled = true,
            TotpSecretProtected = totp.Protect(secret),
        };
        await using var db = h.CreateContext();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        h.ActingUser = user;
        return new TwoFactorAccount(h, user, secret, wrap is null ? totp : wrap(totp), lockout ?? new LoginLockoutService(h.DbContextFactory));
    }

    /// <summary>The code the authenticator shows now, or the one after it, which the server takes already.</summary>
    public string Code(bool next = false) =>
        new Totp(Base32Encoding.ToBytes(secret)).ComputeTotp(DateTime.UtcNow.AddSeconds(next ? 30 : 0));

    public async Task<TotpCheckOutcome> SignInAsync(string code, bool switchOff = false) =>
        (await SignIn.CheckTotpAsync(User.Id, code, null, switchOff)).Outcome;

    /// <summary>The account page: it keeps the person as it first read them.</summary>
    public CurrentUserService Page()
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "anna"), new Claim(ClaimTypes.Name, "anna"), new Claim("uid", User.Id.ToString())], "Cookies")),
        });
        return new CurrentUserService(
            new BlocwerkSettings(),
            h.DbContextFactory,
            new PasswordLoginService(h.DbContextFactory, new PasswordService()),
            Totp,
            accessor: accessor,
            throttle: Throttle,
            secondFactorMail: secondFactorMail);
    }

    /// <summary>Gives the account recovery codes, as switching two-factor on does; <paramref name="keep"/> of them stay.</summary>
    public async Task<IReadOnlyList<string>> AddCodesAsync(int keep = RecoveryCodeFormat.Count)
    {
        await using var db = h.CreateContext();
        var codes = await SecondFactorRows.ReplaceCodesAsync(db, User.Id);
        foreach (var code in codes.Skip(keep))
        {
            Assert.True(await SecondFactorRows.UseCodeAsync(db, User.Id, RecoveryCodeFormat.Read(code)!));
        }

        return codes.Take(keep).ToList();
    }

    public async Task<int> CodesLeftAsync()
    {
        await using var db = h.CreateContext();
        return await db.RecoveryCodes.CountAsync(c => c.UserId == User.Id);
    }

    public async Task ChangeAsync(Action<User> change)
    {
        await using var db = h.CreateContext();
        change(await db.Users.SingleAsync(u => u.Id == User.Id));
        await db.SaveChangesAsync();
    }

    /// <summary>The subjects and texts of the mails sent so far.</summary>
    public IReadOnlyList<(string Subject, string Text)> Mails() => Mail.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == nameof(IEmailSender.SendAsync))
        .Select(c => ((string)c.GetArguments()[1]!, (string)c.GetArguments()[3]!))
        .ToList();

    public async Task<User> ReloadAsync()
    {
        await using var db = h.CreateContext();
        return await db.Users.AsNoTracking().SingleAsync(u => u.Id == User.Id);
    }

    public async Task<bool> HasPasswordAsync(string password) => new PasswordService().Verify((await ReloadAsync()).PasswordHash!, password);
}
