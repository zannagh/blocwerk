// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// People who sign in with a password (sign-in-ways.spec.mjs) and own nothing: <c>way-0</c> to <c>way-7</c>, one for each
/// test, browser and retry, because every run changes how its person signs in. Each has a code to reset the password, as
/// if it had come by mail.
/// </summary>
internal static class SeedSignIn
{
    private const int People = 8;

    public static void Add(BlocwerkDbContext db)
    {
        var passwords = new PasswordService();
        for (var i = 0; i < People; i++)
        {
            var email = $"way-{i}@browser.test";
            var user = new User
            {
                Identifier = $"Way {i}__{email}",
                DisplayName = $"Way {i}",
                Email = email,
                EmailVerified = true,
                LoginUsername = $"way-{i}",
                PasswordHash = passwords.Hash("the-first-password"),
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
}
