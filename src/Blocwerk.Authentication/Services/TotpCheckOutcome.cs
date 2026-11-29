// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Authentication.Services;

/// <summary>The verdict of the second-factor step of a password sign-in (<see cref="PasswordCredentialCheck"/>).</summary>
public enum TotpCheckOutcome
{
    /// <summary>The code is right and unused: sign in.</summary>
    Passed,

    /// <summary>A wrong code. Counted toward the lockout.</summary>
    WrongCode,

    /// <summary>A right code whose time step was already used. Counted toward the lockout.</summary>
    Replayed,

    /// <summary>The account is gone, locked, or has no usable second factor. Nothing more is said.</summary>
    Refused,
}
