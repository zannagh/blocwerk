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
/// The first password of a signed-in person whose account has a confirmed address (<see cref="OwnerProof.MailedCode"/>):
/// it asks for a code sent there, the same one "Forgot password?" sends.
/// </summary>
public sealed class FirstPasswordService(
    ICurrentUserService currentUser,
    IEmailVerificationService codes,
    IPasswordLoginService passwords,
    IDbContextFactory<BlocwerkDbContext> contexts,
    IKioskContext? kiosk = null,
    IApiKeySessionContext? apiKeySession = null)
{
    /// <summary>Sends a code to the account's confirmed address.</summary>
    /// <returns>What came of it.</returns>
    public async Task<EmailVerificationStatus> SendCodeAsync()
    {
        var user = await LoadAsync();
        return (await codes.IssueCodeAsync(EmailVerificationPurpose.PasswordReset, user.Email!, user.Id)).Status;
    }

    /// <summary>Checks the code and stores the password. It ends every browser session, as any new password does.</summary>
    /// <param name="username">The name to sign in with.</param>
    /// <param name="password">The password.</param>
    /// <param name="code">The code from the mail.</param>
    /// <returns>The moment the sessions ended.</returns>
    /// <exception cref="UserFacingException">With the sentence for the person; nothing was stored.</exception>
    public async Task<DateTimeOffset> SetAsync(string username, string password, string code)
    {
        var user = await LoadAsync();

        // Before the code is used up: a name that is taken should not cost a new one.
        if (!await passwords.IsUsernameAvailableAsync(username))
        {
            throw new UserFacingException("Choose another username: 3–64 letters, digits, dots, underscores or hyphens, and not taken yet.");
        }

        var result = await codes.VerifyCodeAsync(EmailVerificationPurpose.PasswordReset, user.Email!, code);
        if (!result.Success || result.UserId != user.Id)
        {
            throw new UserFacingException(result.Status switch
            {
                EmailVerificationStatus.Expired => "That code has expired. Request a new one.",
                EmailVerificationStatus.TooManyAttempts => "Too many attempts. Request a new code.",
                _ => "That code didn't match. Check it and try again.",
            });
        }

        var ended = await passwords.SetPasswordAsync(user.Id, username, password, null, addressProven: true);
        currentUser.InvalidateCache();
        return ended;
    }

    // From the database, not from the circuit's copy: another tab may have set a password meanwhile.
    private async Task<User> LoadAsync()
    {
        OwnDeviceGuard.Ensure(kiosk, apiKeySession, "Changing the password isn't available on a kiosk device.");
        var id = (await currentUser.GetCurrentUserAsync()).Id;
        await using var db = await contexts.CreateDbContextAsync();
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == id && u.DeletedAt == null);
        return OwnerProofRule.For(user) == OwnerProof.MailedCode
            ? user
            : throw new UserFacingException("Your account has changed in the meantime. Please reload the page.");
    }
}
