// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>
/// The one place that says what counts as proof of an account. Every change of a password, an e-mail address or
/// two-factor, and joining accounts, asks here, on the row as it is stored at that moment.
/// </summary>
/// <remarks>Linking a login and connecting a phone are not asked about: the open session is enough for those.</remarks>
public static class OwnerProofRule
{
    /// <summary>What <paramref name="user"/> has to show.</summary>
    /// <param name="user">The account, fresh from the database.</param>
    /// <returns>The proof.</returns>
    public static OwnerProof For(User user) =>
        user.HasPassword ? OwnerProof.Password
        : user.EmailVerified && !string.IsNullOrEmpty(user.Email) ? OwnerProof.MailedCode
        : OwnerProof.None;
}
