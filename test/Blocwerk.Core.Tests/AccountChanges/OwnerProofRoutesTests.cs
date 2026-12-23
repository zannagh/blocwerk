// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using System.Text.RegularExpressions;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>
/// Every route that changes a password, an address or two-factor, or joins accounts, tried with an open session and
/// nothing else, on every kind of account. <see cref="EveryWrite_IsOnARouteOfThisTable"/> fails for a new one.
/// </summary>
public sealed partial class OwnerProofRoutesTests : IDisposable
{
    private const string Password = "correct-horse-1";
    private const string Bare = "logins only";
    private const string WithAddress = "address";
    private const string WithPassword = "password";
    private const string WithTotp = "password and two-factor";

    // The files that write a credential, and what the table or another test asks of them.
    private static readonly string[] Writers =
    [
        "src/Blocwerk.Authentication/Services/CurrentUserService.SecondFactor.cs", // two-factor on and off
        "src/Blocwerk.Authentication/Services/CurrentUserService.cs", // two-factor begun
        "src/Blocwerk.Authentication/Services/RecoveryEmailService.cs", // the address
        "src/Blocwerk.Core/SecondFactor/SecondFactorRows.cs", // two-factor off, for the two callers below
        "src/Blocwerk.Core/Services/AccountDeletionService.Erase.cs", // the deletion, which asks by AccountReauthService
        "src/Blocwerk.Core/Services/PasswordLoginService.cs", // passwords, the reset by mail, a new account
    ];

    private readonly WallTestHarness h = new();
    private readonly EphemeralDataProtectionProvider protection = new();
    private readonly IEmailSender mail = Substitute.For<IEmailSender>();

    public OwnerProofRoutesTests() => mail.IsConfigured.Returns(true);

    public static TheoryData<string, string, bool> Table()
    {
        var table = new TheoryData<string, string, bool>();
        foreach (var kind in new[] { Bare, WithAddress, WithPassword, WithTotp })
        {
            foreach (var route in new[] { "password", "address", "two-factor on", "two-factor off", "joined into another" })
            {
                // An account with only its logins has nothing to show. Two-factor needs a password first in any case.
                table.Add(route, kind, kind == Bare && !route.StartsWith("two-factor", StringComparison.Ordinal));
            }
        }

        return table;
    }

    [Theory]
    [MemberData(nameof(Table))]
    public async Task TheOpenSessionAlone_ChangesOnlyAnAccountThatHasNothingToShow(string route, string kind, bool changes)
    {
        var id = await AddUserAsync(kind);
        var before = await StateAsync(id);

        await TryAsync(route, id);

        Assert.Equal(changes, before != await StateAsync(id));
    }

    [Fact]
    public void EveryWrite_IsOnARouteOfThisTable() => Assert.Equal(Writers, FilesWith(CredentialWrite()));

    /// <summary>The write itself does not know the authenticator, so nobody else may call it.</summary>
    [Fact]
    public void OnlyOneService_SetsThePasswordOfSomebodySignedIn() =>
        Assert.Equal(["src/Blocwerk.Authentication/Services/OwnPasswordService.cs"], FilesWith(PasswordCall()));

    /// <summary>These writes ask for nothing themselves: each caller has checked a code before.</summary>
    [Fact]
    public void OnlyWhoeverCheckedACode_SwitchesTwoFactorOffOrMakesRecoveryCodes()
    {
        const string Services = "src/Blocwerk.Authentication/Services/";

        Assert.Equal([Services + "CurrentUserService.SecondFactor.cs", Services + "RecoveryCodeSignIn.cs"], FilesWith(SwitchOffCall()));
        Assert.Equal([Services + "CurrentUserService.SecondFactor.cs", Services + "RecoveryCodeService.cs"], FilesWith(NewCodesCall()));
    }

    public void Dispose() => h.Dispose();

    private static List<string> FilesWith(Regex pattern)
    {
        var root = FeedBulkSiteScanner.RepoRoot();
        return Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Select(f => (Path: Path.GetRelativePath(root, f).Replace('\\', '/'), File: f))
            .Where(f => !f.Path.Contains("/obj/") && !f.Path.Contains("/bin/") && !f.Path.Contains("/Migrations/"))
            .Where(f => pattern.IsMatch(File.ReadAllText(f.File)))
            .Select(f => f.Path)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    [GeneratedRegex(@"\.SetPasswordAsync\(")]
    private static partial Regex PasswordCall();

    [GeneratedRegex(@"\b(PasswordHash|TotpSecretProtected|TotpEnabled|EmailVerified)\) = \(|\b(PasswordHash|TotpSecretProtected|TotpEnabled|EmailVerified) = [^=]|\w\.Email = [^=]|SetProperty\(\w+ => \w+\.(PasswordHash|TotpSecretProtected|TotpEnabled|EmailVerified|Email)\b")]
    private static partial Regex CredentialWrite();

    private async Task TryAsync(string route, Guid id)
    {
        try
        {
            switch (route)
            {
                case "password":
                    await Passwords(id).SetAsync("another", "another-horse-2", null, null);
                    break;
                case "address":
                    var address = Address(id);
                    await address.StartAsync("new@example.test", null, null);
                    await address.ConfirmAsync(SentCode());
                    break;
                case "two-factor on":
                    var enrolment = await Session(id).BeginTotpEnrollmentAsync(null);
                    await Session(id).ConfirmTotpAsync(DevicePasswordSignIn.DevicePasswordSignInTestHost.CodeFor(enrolment.Secret));
                    break;
                case "two-factor off":
                    await Session(id).DisableTotpAsync("000000");
                    break;
                default:
                    var other = await AddUserAsync(Bare);
                    await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(id, other);
                    break;
            }
        }
        catch (InvalidOperationException)
        {
            // Refused: what is stored decides.
        }
    }

    private string SentCode() => mail.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == nameof(IEmailSender.SendAsync))
        .Select(c => SixDigits().Match((string)c.GetArguments()[3]!).Value)
        .LastOrDefault() ?? "000000";

    [GeneratedRegex(@"SecondFactorRows\.SwitchOffAsync\(")]
    private static partial Regex SwitchOffCall();

    [GeneratedRegex(@"SecondFactorRows\.ReplaceCodesAsync\(")]
    private static partial Regex NewCodesCall();

    [GeneratedRegex("[0-9]{6}")]
    private static partial Regex SixDigits();

    private CurrentUserService Session(Guid userId)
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
            accessor: accessor);
    }

    private RecoveryEmailService Address(Guid userId)
    {
        var session = Session(userId);
        return new RecoveryEmailService(session, Reauth(session), Codes(), mail, h.DbContextFactory, NullLogger<RecoveryEmailService>.Instance);
    }

    private OwnPasswordService Passwords(Guid userId)
    {
        var session = Session(userId);
        return new OwnPasswordService(
            session, Reauth(session), Codes(), new PasswordLoginService(h.DbContextFactory, new PasswordService()), h.DbContextFactory);
    }

    private AccountReauthService Reauth(CurrentUserService session) => new(
        session, h.DbContextFactory, new PasswordService(), new TotpService(protection), new AccountReauthTicketStore(), new AccountReauthThrottle(), new BlocwerkSettings());

    private EmailVerificationService Codes() =>
        new(h.DbContextFactory, new PasswordService(), mail, NullLogger<EmailVerificationService>.Instance);

    private async Task<Guid> AddUserAsync(string kind)
    {
        var (password, totp) = (kind is WithPassword or WithTotp, new TotpService(protection));
        var user = new User
        {
            Identifier = $"climber__{Guid.NewGuid():N}",
            Email = kind == WithAddress ? "old@example.test" : null,
            EmailVerified = kind == WithAddress,
            LoginUsername = password ? "anna" : null,
            PasswordHash = password ? new PasswordService().Hash(Password) : null,
            TotpSecretProtected = kind == WithTotp ? totp.Protect(totp.GenerateSecret()) : null,
            TotpEnabled = kind == WithTotp,
        };
        await using var db = h.CreateContext();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private async Task<(bool Exists, string? Password, string? Email, string? Secret, bool Totp)> StateAsync(Guid id)
    {
        await using var db = h.CreateContext();
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id);
        return (user is not null, user?.PasswordHash, user?.Email, user?.TotpSecretProtected, user?.TotpEnabled ?? false);
    }
}
