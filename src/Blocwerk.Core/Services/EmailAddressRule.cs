// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Net.Mail;
using System.Text;
using MimeKit;

namespace Blocwerk.Core.Services;

/// <summary>What is taken as an e-mail address: the bare address only, with its domain in one spelling.</summary>
public static class EmailAddressRule
{
    private const int MaxLength = 256;

    /// <summary>
    /// Reads <paramref name="text"/> as an address: trimmed, lower case, an international domain in its ASCII form, so
    /// that two spellings of one domain give the same. Codes are kept under that form; an account keeps what was entered.
    /// </summary>
    /// <param name="text">What was entered.</param>
    /// <param name="address">The address, or empty.</param>
    /// <returns>Whether the text is a bare address.</returns>
    public static bool TryRead(string? text, out string address)
    {
        address = string.Empty;
        var entered = text?.Trim().ToLowerInvariant() ?? string.Empty;
        if (entered.Length is 0 or > MaxLength
            || entered.EnumerateRunes().Any(IsRefused)
            || !IsBare(entered))
        {
            return false;
        }

        var at = entered.LastIndexOf('@');
        if (AsciiDomain(entered[(at + 1)..]) is not { } domain)
        {
            return false;
        }

        // The ASCII form of a domain can be longer than what was entered.
        var read = entered[..(at + 1)] + domain;
        if (read.Length > MaxLength)
        {
            return false;
        }

        address = read;
        return true;
    }

    private static bool IsRefused(Rune rune) =>
        Rune.IsControl(rune)
        || Rune.IsWhiteSpace(rune)
        || Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format
        || rune.Value is '"' or '[' or ']';

    // No display name and no comment. MimeKit has to read it too, as it is what sends.
    private static bool IsBare(string text) =>
        MailAddress.TryCreate(text, out var parsed)
        && parsed.DisplayName.Length == 0
        && string.Equals(parsed.Address, text, StringComparison.Ordinal)
        && MailboxAddress.TryParse(text, out _);

    // Null when the domain is none, or is written with characters that only stand in for others.
    private static string? AsciiDomain(string domain)
    {
        if (domain.EndsWith('.'))
        {
            return null;
        }

        var mapping = new IdnMapping { UseStd3AsciiRules = true };
        try
        {
            var ascii = mapping.GetAscii(domain);
            if (Ascii.IsValid(domain))
            {
                return domain;
            }

            return string.Equals(mapping.GetUnicode(ascii), domain, StringComparison.Ordinal) ? ascii : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
