// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Authentication.Services;

/// <summary>What a signed-in person proves again; <see cref="AccountReauthThrottle"/> counts each on its own.</summary>
public enum AccountProof
{
    /// <summary>All of the account's credentials, before deleting it or changing its e-mail address.</summary>
    StepUp,

    /// <summary>The current password, before a new one.</summary>
    CurrentPassword,

    /// <summary>A code, before switching two-factor off.</summary>
    TotpOff,
}
