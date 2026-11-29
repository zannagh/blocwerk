// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The invite token inside what someone pasted into the Join box, read like the companion app's <c>InviteLinkParser</c>:
/// an invite link of this site (<c>https://{this host}/join/{token}</c>, query and fragment ignored), the app's
/// <c>blocwerk-companion://join/{token}</c>, or the bare token. A link to another host is not taken, and a token is ASCII
/// letters, digits, <c>-</c> and <c>_</c> only, so a look-alike letter from another script never reaches the lookup.
/// </summary>
public static class InviteLinkText
{
    /// <summary>The message when the text is neither an invite link of this site nor a token.</summary>
    public const string NotAnInvite = "That isn't an invite link for this site or an invite token.";

    /// <summary>The token in <paramref name="text"/>, or null.</summary>
    /// <param name="text">What was pasted.</param>
    /// <param name="siteHost">This site's host (from the page's base URI); a link must point here.</param>
    /// <returns>The token, or null when there is none.</returns>
    public static string? TokenOf(string? text, string siteHost)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Contains("://", StringComparison.Ordinal))
        {
            return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ? TokenOf(uri, siteHost) : null;
        }

        return IsToken(trimmed) ? trimmed : null;
    }

    private static string? TokenOf(Uri uri, string siteHost)
    {
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (uri.Scheme == "blocwerk-companion")
        {
            return string.Equals(uri.Host, "join", StringComparison.OrdinalIgnoreCase) && parts.Length > 0 && IsToken(parts[0]) ? parts[0] : null;
        }

        if (uri.Scheme is not ("https" or "http") || !string.Equals(uri.Host, siteHost, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var join = Array.IndexOf(parts, "join");
        return join >= 0 && join + 1 < parts.Length && IsToken(parts[join + 1]) ? parts[join + 1] : null;
    }

    // As the app: 8 to 200 characters of ASCII letters, digits, '-' and '_'.
    private static bool IsToken(string text) =>
        text.Length is >= 8 and <= 200 && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
