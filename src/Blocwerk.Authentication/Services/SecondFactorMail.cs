// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Authentication.Services;

/// <summary>
/// Tells the owner by mail what happened to their second factor, if they have a confirmed address. Somebody who holds the
/// password and the codes has the whole account, so this is what warns them. No code is ever in a mail.
/// </summary>
public sealed class SecondFactorMail(IEmailSender mail, ILogger<SecondFactorMail> logger)
{
    private const string IfNot = "If that was you, there is nothing to do. If not, set a new password at once, ";
    private const string Contact = $" If you can't sign in any more, write to {BlocwerkContact.Email}.";

    // A stranger's codes outlive a new password and a sign-out, so new ones are part of the way back.
    private const string CodesAdvice = IfNot + "make new recovery codes and use \"Sign out everywhere\" on your profile." + Contact;
    private const string OffAdvice = IfNot + "use \"Sign out everywhere\" and switch two-factor on again on your profile." + Contact;

    // Whoever switched it on holds the authenticator and the codes: the owner cannot switch it off alone.
    private const string OnAdvice = IfNot + "use \"Sign out everywhere\" on your profile and write to " + BlocwerkContact.Email + ", so we can switch two-factor off.";

    /// <summary>
    /// Sends the mail without making anybody wait: a code is used up by now, and whoever waits for a slow mail server tries
    /// again and loses a second one. The change is stored, so a mail that cannot be sent takes nothing back.
    /// </summary>
    /// <param name="user">The account, as read for the change.</param>
    /// <param name="what">What happened.</param>
    /// <param name="codesLeft">How many recovery codes are left.</param>
    public void Tell(User user, SecondFactorEvent what, int codesLeft) =>
        _ = SendAsync(user, what, codesLeft);

    private static (string Subject, string Happened, string Advice) Text(SecondFactorEvent what, int codesLeft) => what switch
    {
        SecondFactorEvent.RecoveryCodeUsed => (
            "A recovery code was used to sign in",
            $"A recovery code was used to sign in to your Blocwerk account. {Left(codesLeft)}",
            CodesAdvice),
        SecondFactorEvent.SwitchedOffAtSignIn => (
            "A recovery code was used to sign in and switch two-factor off",
            "A recovery code was used to sign in to your Blocwerk account, and two-factor authentication was switched off in the same step. Any other recovery codes no longer work.",
            OffAdvice),
        SecondFactorEvent.SwitchedOff => (
            "Two-factor authentication was switched off",
            "Two-factor authentication was switched off for your Blocwerk account. Any recovery codes no longer work.",
            OffAdvice),
        SecondFactorEvent.SwitchedOn => (
            "Two-factor authentication was switched on",
            "Two-factor authentication was switched on for your Blocwerk account. Signing in with the password now asks for a code as well.",
            OnAdvice),
        _ => (
            "New recovery codes were made",
            "New recovery codes were made for your Blocwerk account. The old ones no longer work.",
            CodesAdvice),
    };

    private static string Left(int codes) => codes == 1 ? "1 is left." : $"{codes} are left.";

    private async Task SendAsync(User user, SecondFactorEvent what, int codesLeft)
    {
        try
        {
            if (!user.EmailVerified || string.IsNullOrEmpty(user.Email) || !mail.IsConfigured)
            {
                return;
            }

            var (subject, happened, advice) = Text(what, codesLeft);
            await mail.SendAsync(user.Email, subject, $"<p>{happened}</p><p>{advice}</p>", $"{happened}\n\n{advice}");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The mail about an account's second factor could not be sent");
        }
    }
}
