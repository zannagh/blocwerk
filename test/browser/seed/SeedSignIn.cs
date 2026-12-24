// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// People who sign in with a password (sign-in-ways, second-factor) and own nothing: <c>way-0</c> to <c>way-11</c>, one for each
/// test, browser and retry, because every run changes how its person signs in. Each has a code to reset the password, as
/// if it had come by mail. <c>mail-0</c> to <c>mail-3</c> came with a provider: a confirmed address and such a code, but
/// neither a username nor a password.
/// </summary>
internal static class SeedSignIn
{
    private const int People = 12;
    private const int MailPeople = 4;

    /// <summary>What new-password.spec.mjs changes a password from and to, so that a retry finds the same.</summary>
    public const string PasswordToChange = "a-password-for-the-test";

    public static void Add(BlocwerkDbContext db)
    {
        var passwords = new PasswordService();
        for (var i = 0; i < People; i++)
        {
            AddPerson(db, passwords, $"way-{i}", hasPassword: true);
        }

        for (var i = 0; i < MailPeople; i++)
        {
            AddPerson(db, passwords, $"mail-{i}", hasPassword: false);
        }
    }

    private static void AddPerson(BlocwerkDbContext db, PasswordService passwords, string name, bool hasPassword)
    {
        var email = $"{name}@browser.test";
        var user = new User
        {
            Identifier = $"{name}__{email}",
            DisplayName = name,
            Email = email,
            EmailVerified = true,
            LoginUsername = hasPassword ? name : null,
            PasswordHash = hasPassword ? passwords.Hash("the-first-password") : null,
            TermsAcceptedAt = DateTimeOffset.UtcNow,
        };
        db.Users.Add(user);
        db.EmailVerificationCodes.Add(new EmailVerificationCode
        {
            Purpose = EmailVerificationPurpose.PasswordReset,
            Email = email,
            UserId = user.Id,
            CodeHash = passwords.Hash("246810"),
            ExpiresUtc = DateTimeOffset.UtcNow.AddDays(1),
        });
    }
}
