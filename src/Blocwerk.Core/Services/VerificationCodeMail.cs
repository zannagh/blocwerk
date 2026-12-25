// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>The mail that carries a verification code.</summary>
internal static class VerificationCodeMail
{
    public static Task SendAsync(
        IEmailSender sender,
        EmailVerificationPurpose purpose,
        string email,
        string code,
        CancellationToken ct)
    {
        var action = purpose switch
        {
            EmailVerificationPurpose.PasswordReset => "set your password",
            EmailVerificationPurpose.Signup => "finish signing up",
            _ => "verify your email address",
        };

        // The code is in the body only. A subject line is the one part of a message that travels in
        // clear through relay logs, lock-screen notifications and mail-client previews, so it must not
        // carry the secret.
        var subject = "Your Blocwerk verification code";
        var htmlBody =
            $"<p>Use this code to {action}:</p>" +
            $"<p style=\"font-size:28px;font-weight:700;letter-spacing:4px\">{code}</p>" +
            "<p>It expires in 10 minutes. If you didn't request it, you can ignore this email.</p>";
        var textBody =
            $"Use this code to {action}: {code}\n\n" +
            "It expires in 10 minutes. If you didn't request it, you can ignore this email.";

        return sender.SendAsync(email, subject, htmlBody, textBody, ct);
    }
}
