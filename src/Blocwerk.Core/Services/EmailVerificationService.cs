using System.Net.Mail;
using System.Security.Cryptography;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// DB-backed <see cref="IEmailVerificationService"/>. Codes are 6-digit, cryptographically random, hashed
/// with <see cref="IPasswordService"/> (PBKDF2) before storage, and expire 10 minutes after issue. Sends are
/// limited per (email, purpose): a minimum interval between them plus a ceiling over a rolling window.
/// Codes to new addresses are also limited by <see cref="ISignupCodeLimit"/>.
/// </summary>
public class EmailVerificationService : IEmailVerificationService
{
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan RateLimitWindow = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan MinResendInterval = TimeSpan.FromSeconds(60);
    private const int MaxCodesPerWindow = 5;
    private const int MaxVerifyAttempts = 5;

    // Wrong tries over all codes of one address and purpose, so asking for new codes does not buy more. An hour, not
    // longer: somebody else's tries must not keep the owner out for long.
    private const int MaxWrongPerHour = 15;

    /// <summary>
    /// The one answer to a reset code that is wrong, too old or tried too often, and to an address without an account: a
    /// second one would tell which addresses have one. It names the wait for all of them.
    /// </summary>
    public const string CodeRefused =
        "That code doesn't work. Check it, or request a new one. After 15 wrong codes within an hour, it can take an hour or longer until one works again.";

    /// <summary>What a page says when a code's tries are used up, and that a new code may not help at once.</summary>
    public const string TriesUsedUp =
        "Too many wrong codes. Request a new one. After 15 wrong codes within an hour, it can take an hour or longer until one works again.";

    // A fixed dummy hash, computed once (IPasswordService is a singleton), used only to spend comparable
    // PBKDF2 CPU on the no-live-code path so response time doesn't reveal whether a live code exists.
    private static string? dummyCodeHash;

    private readonly IDbContextFactory<BlocwerkDbContext> dbContextFactory;
    private readonly IPasswordService passwordService;
    private readonly IEmailSender emailSender;
    private readonly ILogger<EmailVerificationService> logger;
    private readonly ISignupCodeLimit? signupCodes;

    public EmailVerificationService(
        IDbContextFactory<BlocwerkDbContext> dbContextFactory,
        IPasswordService passwordService,
        IEmailSender emailSender,
        ILogger<EmailVerificationService> logger,
        ISignupCodeLimit? signupCodes = null)
    {
        this.dbContextFactory = dbContextFactory;
        this.passwordService = passwordService;
        this.emailSender = emailSender;
        this.logger = logger;
        this.signupCodes = signupCodes;
    }

    public async Task<IssueResult> IssueCodeAsync(
        EmailVerificationPurpose purpose,
        string email,
        Guid? userId,
        CancellationToken ct = default)
    {
        if (ReadAddress(purpose, email) is not { } normalized)
        {
            return new IssueResult(EmailVerificationStatus.Invalid);
        }

        // Gate on SMTP before touching the DB: with no way to deliver the code, issuing one is pointless.
        if (!emailSender.IsConfigured)
        {
            return new IssueResult(EmailVerificationStatus.EmailNotConfigured);
        }

        var now = DateTimeOffset.UtcNow;
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(ct);

        var code = GenerateCode();
        var entry = new EmailVerificationCode
        {
            Purpose = purpose,
            Email = normalized,
            CodeHash = passwordService.Hash(code),
            UserId = userId,
            CreatedUtc = now,

            // Not valid before its mail is out: VerifyCodeAsync passes over it, and the earlier code still works.
            ExpiresUtc = now,
            AttemptCount = 0,
        };
        if (!await TakePlaceAsync(dbContext, entry, ct))
        {
            return new IssueResult(EmailVerificationStatus.Throttled);
        }

        if (await SendOrGiveBackAsync(dbContext, entry, code, ct) is { } refusal)
        {
            return new IssueResult(refusal);
        }

        await MakeValidAsync(dbContext, entry, now);
        return new IssueResult(EmailVerificationStatus.Success);
    }

    public async Task<VerifyResult> VerifyCodeAsync(
        EmailVerificationPurpose purpose,
        string email,
        string code,
        CancellationToken ct = default)
    {
        if (ReadAddress(purpose, email) is not { } normalized || string.IsNullOrWhiteSpace(code))
        {
            return new VerifyResult(EmailVerificationStatus.Invalid);
        }

        var now = DateTimeOffset.UtcNow;
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(ct);

        // The latest unconsumed code for this (email, purpose). Generic "Invalid" when there is none, so a
        // caller can't tell an unknown email apart from a wrong code (matters for password-reset). One whose mail is not
        // out yet expires the moment it was made: a try on it would be lost with it when the mail fails.
        var entry = await dbContext.EmailVerificationCodes
            .Where(c => c.Email == normalized && c.Purpose == purpose && c.ConsumedUtc == null && c.ExpiresUtc > c.CreatedUtc)
            .OrderByDescending(c => c.CreatedUtc)
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);

        if (entry is null)
        {
            // Timing equalization: a wrong guess against a LIVE code runs PBKDF2, so the no-live-entry path
            // must spend comparable CPU or an attacker could time the response to learn whether a live code
            // exists for this (email, purpose).
            SpendAHash(code);
            return new VerifyResult(EmailVerificationStatus.Invalid);
        }

        if (entry.ExpiresUtc < now)
        {
            SpendAHash(code);
            return new VerifyResult(DeadCode(purpose, EmailVerificationStatus.Expired));
        }

        if (!await TryCountAsync(dbContext, entry, now, ct))
        {
            LimitNotice.Reached(logger, "mailed codes");
            SpendAHash(code);
            return new VerifyResult(DeadCode(purpose, EmailVerificationStatus.TooManyAttempts));
        }

        if (!passwordService.Verify(entry.CodeHash, code))
        {
            return new VerifyResult(EmailVerificationStatus.Invalid);
        }

        return await UseUpAsync(dbContext, entry.Id, now, ct)
            ? new VerifyResult(EmailVerificationStatus.Success, entry.UserId)
            : new VerifyResult(EmailVerificationStatus.Invalid);
    }

    // Mails the code of the place just taken. When it is not sent, the place is free again, so the user can retry
    // immediately, and an earlier code still works. The answer of the limit for new addresses, or null once the mail is out.
    private async Task<EmailVerificationStatus?> SendOrGiveBackAsync(
        BlocwerkDbContext db, EmailVerificationCode entry, string code, CancellationToken ct)
    {
        // Asked only now, so an address that is refused or got a code moments ago takes nothing from the limit.
        if (signupCodes?.Refusal(entry.Purpose) is { } refusal)
        {
            await GiveBackAsync(db, entry.Id);
            return refusal;
        }

        // The plaintext code lives only in this email, never in a log or the result.
        try
        {
            await VerificationCodeMail.SendAsync(emailSender, entry.Purpose, entry.Email, code, ct);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError("Failed to send a {Purpose} verification code: {Failure}.", entry.Purpose, MailFailure.Describe(ex));
            await GiveBackAsync(db, entry.Id);
            throw;
        }
    }

    private static Task GiveBackAsync(BlocwerkDbContext db, Guid id) =>
        db.EmailVerificationCodes.Where(c => c.Id == id).ExecuteDeleteAsync(CancellationToken.None);

    // The mail is out, so nothing is cancelled any more: the code becomes valid, and only the newest one stays so.
    private static async Task MakeValidAsync(BlocwerkDbContext db, EmailVerificationCode entry, DateTimeOffset now)
    {
        await db.EmailVerificationCodes.Where(c => c.Id == entry.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ExpiresUtc, now + CodeLifetime), CancellationToken.None);
        await db.EmailVerificationCodes
            .Where(c => c.Email == entry.Email && c.Purpose == entry.Purpose && c.ConsumedUtc == null && c.Id != entry.Id && c.CreatedUtc <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedUtc, (DateTimeOffset?)now), CancellationToken.None);
    }

    /// <summary>
    /// Counts one try, before the code is compared: the database counts and decides in one statement, so tries that arrive
    /// together cannot share a count. False when none is left.
    /// </summary>
    private static async Task<bool> TryCountAsync(
        BlocwerkDbContext db, EmailVerificationCode entry, DateTimeOffset now, CancellationToken ct)
    {
        // Only the newest code is tried, so the counts of the others stand still.
        var hourAgo = now.AddHours(-1);
        var before = await db.EmailVerificationCodes
            .Where(c => c.Email == entry.Email && c.Purpose == entry.Purpose && c.Id != entry.Id && c.CreatedUtc >= hourAgo)
            .SumAsync(c => c.AttemptCount, ct);
        var allowed = Math.Min(MaxVerifyAttempts, MaxWrongPerHour - before);
        return await db.EmailVerificationCodes
            .Where(c => c.Id == entry.Id && c.ConsumedUtc == null && c.AttemptCount < allowed)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.AttemptCount, c => c.AttemptCount + 1), ct) == 1;
    }

    // A right code: true for the one caller that used it up. It was no wrong try, so its count goes back.
    private static async Task<bool> UseUpAsync(BlocwerkDbContext db, Guid id, DateTimeOffset now, CancellationToken ct) =>
        await db.EmailVerificationCodes
            .Where(c => c.Id == id && c.ConsumedUtc == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.ConsumedUtc, (DateTimeOffset?)now)
                .SetProperty(c => c.AttemptCount, c => c.AttemptCount - 1), ct) == 1;

    // A reset code exists only for an address that has an account, so a code that ran out answers like a wrong one:
    // anything else tells a stranger which addresses have one. The other codes go to whoever typed the address.
    private static EmailVerificationStatus DeadCode(EmailVerificationPurpose purpose, EmailVerificationStatus status) =>
        purpose == EmailVerificationPurpose.PasswordReset ? EmailVerificationStatus.Invalid : status;

    // Stores the code unless the address got one within MinResendInterval or MaxCodesPerWindow in the window. Several requests
    // at once take their places one after the other. The mail is sent afterwards: a slow mail server holds no transaction.
    private static async Task<bool> TakePlaceAsync(BlocwerkDbContext dbContext, EmailVerificationCode entry, CancellationToken ct)
    {
        await using var held = await LimitLock.HoldNameAsync(dbContext, $"mailed-code:{entry.Purpose}:{entry.Email}", ct);
        var windowStart = entry.CreatedUtc - RateLimitWindow;
        var recent = await dbContext.EmailVerificationCodes
            .Where(c => c.Email == entry.Email && c.Purpose == entry.Purpose && c.CreatedUtc >= windowStart)
            .Select(c => c.CreatedUtc)
            .ToListAsync(ct);
        if (recent.Count >= MaxCodesPerWindow || recent.Any(created => created > entry.CreatedUtc - MinResendInterval))
        {
            return false;
        }

        dbContext.EmailVerificationCodes.Add(entry);
        await dbContext.SaveChangesAsync(ct);
        await held.CommitAsync(ct);
        return true;
    }

    // The same time as checking a code, against a fixed hash.
    private void SpendAHash(string code)
    {
        dummyCodeHash ??= passwordService.Hash("000000");
        passwordService.Verify(dummyCodeHash, code);
    }

    // A 6-digit code drawn uniformly from 000000..999999 with a cryptographic RNG (no modulo bias since
    // 1_000_000 divides the sampled range evenly).
    private static string GenerateCode()
    {
        var value = RandomNumberGenerator.GetInt32(0, 1_000_000);
        return value.ToString("D6");
    }

    // Null when the text is no address. A reset code goes to what an account already has stored, which may be an older
    // form such as "name <x@y.example>": that is read more widely, so the account keeps its way in.
    private static string? ReadAddress(EmailVerificationPurpose purpose, string email)
    {
        if (purpose != EmailVerificationPurpose.PasswordReset)
        {
            return EmailAddressRule.TryRead(email, out var address) ? address : null;
        }

        var stored = email?.Trim().ToLowerInvariant() ?? string.Empty;
        return !string.IsNullOrWhiteSpace(stored) && MailAddress.TryCreate(stored, out _) ? stored : null;
    }
}
