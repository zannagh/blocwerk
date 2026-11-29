// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Authentication.Services;

/// <summary>The verdict of the password step of a password sign-in (<see cref="PasswordCredentialCheck"/>).</summary>
public enum PasswordCheckOutcome
{
    /// <summary>Unknown login, no password on the account, a wrong password or a locked account: one answer for all.</summary>
    Failed,

    /// <summary>The password is right and the account has no second factor: sign in.</summary>
    Passed,

    /// <summary>The password is right and the account has two-factor on: a code must follow.</summary>
    TotpRequired,
}
