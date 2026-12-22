// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>What somebody at an open session has to show before the account's password or e-mail address changes.</summary>
public enum OwnerProof
{
    /// <summary>Nothing: the account has only its linked logins.</summary>
    None,

    /// <summary>A code sent to the confirmed address: the account has one, but no password.</summary>
    MailedCode,

    /// <summary>The password, and the authenticator's code while two-factor is on.</summary>
    Password,
}
