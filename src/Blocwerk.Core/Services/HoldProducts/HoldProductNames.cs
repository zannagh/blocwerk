// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Moderation;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>The checks a typed manufacturer name, product name and buy link pass before they are stored.</summary>
internal static class HoldProductNames
{
    /// <summary>
    /// The trimmed name, or a refusal when it is blank, has no letter or digit, is too long, has a line break or another
    /// control character inside, or has a refused word. A rename leaves the words out (<paramref name="checkWords"/>) and
    /// checks them against the stored name itself.
    /// </summary>
    public static string Checked(string? name, int maxLength, string what, bool checkWords = true)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (HoldMatchKey.Of(trimmed).Length == 0)
        {
            throw new UserFacingException($"Enter a {what} name.");
        }

        if (trimmed.Length > maxLength)
        {
            throw new UserFacingException($"A {what} name can be at most {maxLength} characters.");
        }

        // Names are written into the log too: a line break inside one could pass for a log line of its own.
        if (trimmed.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029'))
        {
            throw new UserFacingException($"A {what} name can't contain line breaks or other control characters.");
        }

        // Names are shown to every wall as plain text; a web address belongs in the buy link, which is reviewed as one.
        if (trimmed.Contains("://", StringComparison.Ordinal) || trimmed.Contains("www.", StringComparison.OrdinalIgnoreCase))
        {
            throw new UserFacingException($"A {what} name can't contain a web address. Put the shop's address in the buy link.");
        }

        if (checkWords)
        {
            ProhibitedWordList.EnsureAllowed(trimmed);
        }

        return trimmed;
    }

    /// <summary>The buy link as stored: null for blank, otherwise an absolute http or https address.</summary>
    public static string? CheckedUrl(string? url)
    {
        var trimmed = url?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > HoldProduct.BuyUrlMaxLength
            || !Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new UserFacingException("The buy link must be a web address starting with https:// or http://.");
        }

        return uri.AbsoluteUri;
    }
}
