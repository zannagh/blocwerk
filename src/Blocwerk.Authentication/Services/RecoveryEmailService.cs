// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Authentication.Services;

/// <summary>
/// Changes the signed-in person's e-mail address, in two steps: who they are (<see cref="StartAsync"/>), then the code
/// sent to the new address (<see cref="ConfirmAsync"/>). Whoever reads a confirmed address can set a new password, so
/// changing one asks for the password (<see cref="OwnerProofRule"/>).
/// </summary>
/// <remarks>Scoped: a proof and the address it was given for live on this one circuit and nowhere else.</remarks>
public sealed class RecoveryEmailService(
    ICurrentUserService currentUser,
    IAccountReauthService reauth,
    IEmailVerificationService codes,
    IEmailSender mail,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ILogger<RecoveryEmailService> logger,
    IKioskContext? kiosk = null,
    IApiKeySessionContext? apiKeySession = null,
    TimeProvider? clock = null)
{
    /// <summary>How long a proof counts: as long as the code that is on its way.</summary>
    public static readonly TimeSpan ProofLifetime = TimeSpan.FromMinutes(10);

    private (AccountState Account, DateTimeOffset At)? proof;
    private (AccountState Account, string Email)? waiting;

    private DateTimeOffset Now => (clock ?? TimeProvider.System).GetUtcNow();

    /// <summary>What the person has to show before the next code is sent.</summary>
    /// <returns><see cref="OwnerProof.None"/> also while the password entered before still counts.</returns>
    public async Task<OwnerProof> NeededProofAsync()
    {
        var user = await LoadAsync();
        return HasProof(user) ? OwnerProof.None : OwnerProofRule.For(user);
    }

    /// <summary>Checks who the person is and sends a code to <paramref name="address"/>.</summary>
    /// <param name="address">The new address.</param>
    /// <param name="password">The account's password, if it has one.</param>
    /// <param name="code">The authenticator's code, if two-factor is on.</param>
    /// <returns>What came of it.</returns>
    public async Task<RecoveryEmailResult> StartAsync(string address, string? password, string? code)
    {
        EnsureOwnDevice();
        var user = await LoadAsync();
        var email = (address ?? string.Empty).Trim().ToLowerInvariant();
        if (user.EmailVerified && email == user.Email)
        {
            return RecoveryEmailResult.Unchanged;
        }

        if (await RefusalAsync(user, password, code) is { } refusal)
        {
            return refusal;
        }

        var issued = await codes.IssueCodeAsync(EmailVerificationPurpose.VerifyEmail, email, user.Id);
        if (issued.Status != EmailVerificationStatus.Success)
        {
            return Map(issued.Status);
        }

        waiting = (AccountState.Of(user), email);
        return RecoveryEmailResult.CodeSent;
    }

    /// <summary>Checks the code and stores the address it was sent to, whatever the page shows by now.</summary>
    /// <param name="code">The code from the mail.</param>
    /// <returns>What came of it.</returns>
    public async Task<RecoveryEmailResult> ConfirmAsync(string code)
    {
        EnsureOwnDevice();
        var user = await LoadAsync();

        // Begun while there was nothing to show, or before a new password: the owner has changed the account since.
        if (waiting is not { } sent || sent.Account != AccountState.Of(user))
        {
            return RecoveryEmailResult.Expired;
        }

        var result = await codes.VerifyCodeAsync(EmailVerificationPurpose.VerifyEmail, sent.Email, code);
        if (!result.Success)
        {
            return Map(result.Status);
        }

        if (result.UserId != user.Id)
        {
            return RecoveryEmailResult.WrongCode;
        }

        (waiting, proof) = (null, null);
        var (stored, previous) = await StoreAsync(user.Id, sent.Email);
        if (!stored)
        {
            return RecoveryEmailResult.AddressTaken;
        }

        currentUser.InvalidateCache();
        if (previous is not null)
        {
            await TellPreviousAsync(previous);
        }

        return RecoveryEmailResult.Saved;
    }

    private static RecoveryEmailResult Map(EmailVerificationStatus status) => status switch
    {
        EmailVerificationStatus.Throttled => RecoveryEmailResult.Throttled,
        EmailVerificationStatus.TooManyFromNetwork => RecoveryEmailResult.TooManyFromNetwork,
        EmailVerificationStatus.EmailNotConfigured => RecoveryEmailResult.NotConfigured,
        EmailVerificationStatus.Expired => RecoveryEmailResult.Expired,
        EmailVerificationStatus.TooManyAttempts => RecoveryEmailResult.TooManyAttempts,
        _ => RecoveryEmailResult.WrongCode,
    };

    private async Task<RecoveryEmailResult?> RefusalAsync(User user, string? password, string? code)
    {
        var needed = OwnerProofRule.For(user);
        if (needed == OwnerProof.None || HasProof(user))
        {
            return null;
        }

        if (needed == OwnerProof.MailedCode)
        {
            return RecoveryEmailResult.PasswordFirst;
        }

        // Nothing entered is no wrong try.
        if (string.IsNullOrEmpty(password) || (user.HasTotp && string.IsNullOrWhiteSpace(code)))
        {
            return RecoveryEmailResult.ProofMissing;
        }

        if (!await reauth.VerifyAsync(password, code))
        {
            return RecoveryEmailResult.NotProven;
        }

        proof = (AccountState.Of(user), Now);
        return null;
    }

    private bool HasProof(User user) =>
        proof is { } given && given.Account == AccountState.Of(user) && Now - given.At <= ProofLifetime;

    private void EnsureOwnDevice() => OwnDeviceGuard.Ensure(kiosk, apiKeySession, "Email can't be changed from a kiosk device.");

    // From the database, not from the circuit's copy: the password may have been set in another tab.
    private async Task<User> LoadAsync()
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync();
        return await db.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id && u.DeletedAt == null);
    }

    private async Task<(bool Stored, string? Previous)> StoreAsync(Guid userId, string email)
    {
        await using var db = await contexts.CreateDbContextAsync();
        var user = await db.Users.FirstAsync(u => u.Id == userId && u.DeletedAt == null);
        var previous = user.EmailVerified ? user.Email : null;
        (user.Email, user.EmailVerified) = (email, true);
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await OpenResetCodes.UseUpAsync(db, userId, Now);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return (true, previous);
        }
        catch (DbUpdateException)
        {
            // The unique index: confirmed on another account already.
            return (false, null);
        }
    }

    // The change is stored by now, so a mail that cannot be sent takes nothing back.
    private async Task TellPreviousAsync(string previous)
    {
        const string Changed = "The e-mail address of your Blocwerk account was changed, and this address no longer belongs to it.";
        const string Advice = $"If that was you, there is nothing to do. If not, write to {BlocwerkContact.Email} at once. If you can still sign in, also set a new password and use \"Sign out everywhere\" on your profile.";
        try
        {
            await mail.SendAsync(previous, "Your Blocwerk e-mail address was changed", $"<p>{Changed}</p><p>{Advice}</p>", $"{Changed}\n\n{Advice}");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The mail about a changed address could not be sent");
        }
    }

    // What a proof was given for: after a new password, a new address or two-factor switched, it is another account to it.
    private readonly record struct AccountState(Guid UserId, OwnerProof Proof, bool HasTotp, string? Email, DateTimeOffset? SessionsEndedAt)
    {
        public static AccountState Of(User user) =>
            new(user.Id, OwnerProofRule.For(user), user.HasTotp, user.EmailVerified ? user.Email : null, user.SessionsEndedAt);
    }
}
