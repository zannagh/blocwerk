// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>What last happened to an account's second factor that its owner should hear about. Stored as a number.</summary>
public enum SecondFactorEvent
{
    /// <summary>A recovery code was used to sign in.</summary>
    RecoveryCodeUsed = 1,

    /// <summary>Two-factor was switched off by somebody signed in, with whichever code.</summary>
    SwitchedOff = 2,

    /// <summary>New recovery codes were made.</summary>
    NewCodes = 3,

    /// <summary>A recovery code was used to sign in and switched two-factor off in the same step.</summary>
    SwitchedOffAtSignIn = 4,

    /// <summary>Two-factor was switched on; whoever did it holds the authenticator and the codes.</summary>
    SwitchedOn = 5,
}
