// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>
/// How long a mailed code is and how often it may be got wrong. A code that sets a password is longer than the others,
/// and may be got wrong more often within an hour, so that somebody else's tries keep its owner out less easily.
/// </summary>
public static class MailedCodeRules
{
    /// <summary>The digits of the code.</summary>
    public static int Digits(EmailVerificationPurpose purpose) =>
        purpose == EmailVerificationPurpose.PasswordReset ? 8 : 6;

    /// <summary>
    /// Wrong tries over all codes of one address and purpose within an hour, so asking for new codes does not buy more.
    /// An hour, not longer: somebody else's tries must not keep the owner out for long.
    /// </summary>
    public static int MaxWrongPerHour(EmailVerificationPurpose purpose) =>
        purpose == EmailVerificationPurpose.PasswordReset ? 100 : 15;
}
