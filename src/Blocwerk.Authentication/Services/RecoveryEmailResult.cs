// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Authentication.Services;

/// <summary>What came of a step in <see cref="RecoveryEmailService"/>.</summary>
public enum RecoveryEmailResult
{
    /// <summary>The code is on its way to the new address.</summary>
    CodeSent,

    /// <summary>The new address is stored.</summary>
    Saved,

    /// <summary>The password or the authenticator's code was wrong, or there were too many wrong ones.</summary>
    NotProven,

    /// <summary>The password or the authenticator's code was not entered, or it is too long ago.</summary>
    ProofMissing,

    /// <summary>The account has a confirmed address but no password: that comes first.</summary>
    PasswordFirst,

    /// <summary>The address is the one that is confirmed already.</summary>
    Unchanged,

    /// <summary>The code, or the address, was not right.</summary>
    WrongCode,

    /// <summary>The code is too old, none was sent from this page, or the account has changed since.</summary>
    Expired,

    /// <summary>Too many wrong codes.</summary>
    TooManyAttempts,

    /// <summary>A code was sent to this address moments ago.</summary>
    Throttled,

    /// <summary>Too many codes to new addresses were requested from this network.</summary>
    TooManyFromNetwork,

    /// <summary>The server sends no mail.</summary>
    NotConfigured,

    /// <summary>Another account has this address.</summary>
    AddressTaken,
}
