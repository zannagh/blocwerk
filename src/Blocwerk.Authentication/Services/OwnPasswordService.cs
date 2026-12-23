// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Authentication.Services;

/// <summary>
/// The password a signed-in person sets for their own account; the only way there. It asks for what
/// <see cref="OwnerProofRule"/> says: the current password, with the authenticator's code if two-factor is on, or a code
/// sent to the confirmed address, the same one "Forgot password?" sends.
/// </summary>
public sealed class OwnPasswordService(
    ICurrentUserService currentUser,
    IAccountReauthService reauth,
    IEmailVerificationService codes,
    IPasswordLoginService passwords,
    IDbContextFactory<BlocwerkDbContext> contexts,
    IKioskContext? kiosk = null,
    IApiKeySessionContext? apiKeySession = null)
{
    /// <summary>Sends a code to the account's confirmed address, for a first password.</summary>
    /// <returns>What came of it.</returns>
    public async Task<EmailVerificationStatus> SendCodeAsync()
    {
        var user = await LoadAsync();
        if (OwnerProofRule.For(user) != OwnerProof.MailedCode)
        {
            throw Changed();
        }

        return (await codes.IssueCodeAsync(EmailVerificationPurpose.PasswordReset, user.Email!, user.Id)).Status;
    }

    /// <summary>Checks who the person is and stores the password. It ends every browser session, as any new password does.</summary>
    /// <param name="username">The name to sign in with.</param>
    /// <param name="password">The new password.</param>
    /// <param name="currentPassword">The current one, if there is one.</param>
    /// <param name="code">The authenticator's code, or for a first password the one from the mail.</param>
    /// <returns>The moment the sessions ended.</returns>
    /// <exception cref="UserFacingException">With the sentence for the person; nothing was stored.</exception>
    public async Task<DateTimeOffset> SetAsync(string username, string password, string? currentPassword, string? code)
    {
        var user = await LoadAsync();

        var needed = OwnerProofRule.For(user);
        if (needed == OwnerProof.Password)
        {
            await EnsureOwnerAsync(user, username, password, currentPassword, code);
        }
        else if (needed == OwnerProof.MailedCode)
        {
            await EnsureMailedCodeAsync(user, username, password, code);
        }

        var ended = await passwords.SetPasswordAsync(
            user.Id, username, password, currentPassword, addressProven: needed == OwnerProof.MailedCode);
        currentUser.InvalidateCache();
        return ended;
    }

    private static UserFacingException Changed() => new("Your account has changed in the meantime. Please reload the page.");

    private async Task EnsureOwnerAsync(User user, string username, string password, string? currentPassword, string? code)
    {
        // Nothing entered is no wrong try. A page from before two-factor was switched on has no field for the code.
        if (string.IsNullOrEmpty(currentPassword))
        {
            throw new UserFacingException("Please enter your current password.");
        }

        if (user.HasTotp && string.IsNullOrWhiteSpace(code))
        {
            throw new UserFacingException("Please enter the code from your authenticator too. If there is no field for it, reload the page.");
        }

        await EnsureStorableAsync(user, username, password);
        if (!await reauth.VerifyAsync(currentPassword, code))
        {
            throw new UserFacingException(
                $"That didn't match. Check your current password{(user.HasTotp ? " and code" : string.Empty)}. {WrongTryLimit.Sentence}");
        }
    }

    private async Task EnsureMailedCodeAsync(User user, string username, string password, string? code)
    {
        // A page from before the address was confirmed has no field for the code.
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new UserFacingException("Please enter the code we sent to your confirmed address. If there is no field for it, reload the page.");
        }

        await EnsureStorableAsync(user, username, password);
        var result = await codes.VerifyCodeAsync(EmailVerificationPurpose.PasswordReset, user.Email!, code ?? string.Empty);
        if (!result.Success || result.UserId != user.Id)
        {
            throw new UserFacingException(EmailVerificationService.CodeRefused);
        }
    }

    // Before a code is used up: a name that is taken or too short a password should not cost a new one.
    private async Task EnsureStorableAsync(User user, string username, string password)
    {
        var keepsName = string.Equals(username?.Trim(), user.LoginUsername, StringComparison.OrdinalIgnoreCase);
        if (!keepsName && !await passwords.IsUsernameAvailableAsync(username ?? string.Empty))
        {
            throw new UserFacingException("Choose another username: 3–64 letters, digits, dots, underscores or hyphens, and not taken yet.");
        }

        if (string.IsNullOrEmpty(password) || password.Length < PasswordLoginService.MinPasswordLength)
        {
            throw new UserFacingException($"Password must be at least {PasswordLoginService.MinPasswordLength} characters.");
        }
    }

    // From the database, not from the circuit's copy: another tab may have set a password meanwhile.
    private async Task<User> LoadAsync()
    {
        OwnDeviceGuard.Ensure(kiosk, apiKeySession, "Changing the password isn't available on a kiosk device.");
        var id = (await currentUser.GetCurrentUserAsync()).Id;
        await using var db = await contexts.CreateDbContextAsync();
        return await db.Users.AsNoTracking().FirstAsync(u => u.Id == id && u.DeletedAt == null);
    }
}
