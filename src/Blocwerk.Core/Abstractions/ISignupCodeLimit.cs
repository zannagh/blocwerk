// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Abstractions;

/// <summary>
/// How many codes are mailed to addresses nobody has confirmed yet, apart from the limit per address they go to: at sign-up
/// and for a signed-in person's new address. A reset code goes to an address an account has already and is never refused.
/// </summary>
public interface ISignupCodeLimit
{
    /// <summary>Takes one code.</summary>
    /// <param name="purpose">What the code is for.</param>
    /// <returns>Null to go on, or why no code is sent now.</returns>
    EmailVerificationStatus? Refusal(EmailVerificationPurpose purpose);
}
