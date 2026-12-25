// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using MailKit.Net.Smtp;

namespace Blocwerk.Core.Services;

/// <summary>
/// What the log says about a mail that failed: the kind of failure and the status code. Never the message, which can
/// repeat what the mail server answered, the recipient's address included.
/// </summary>
internal static class MailFailure
{
    public static string Describe(Exception failure) => failure is SmtpCommandException command
        ? $"{nameof(SmtpCommandException)} {command.ErrorCode} {(int)command.StatusCode}"
        : failure.GetType().Name;
}
