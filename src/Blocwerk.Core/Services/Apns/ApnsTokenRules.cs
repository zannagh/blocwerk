// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Apns;

/// <summary>What a device token and the app's instance address must look like before they are stored.</summary>
public static class ApnsTokenRules
{
    /// <summary>The shortest token accepted, in hex characters (Apple's are 64 today; the length is not promised).</summary>
    public const int MinTokenLength = 32;

    /// <summary>The longest token accepted, in hex characters.</summary>
    public const int MaxTokenLength = 200;

    /// <summary>The longest instance address accepted.</summary>
    public const int MaxInstanceUrlLength = 512;

    /// <summary>The token in lowercase hex, or null when it is not an even-length hex string of an accepted length.</summary>
    public static string? Normalize(string? token)
    {
        var trimmed = token?.Trim();
        if (string.IsNullOrEmpty(trimmed)
            || trimmed.Length < MinTokenLength
            || trimmed.Length > MaxTokenLength
            || trimmed.Length % 2 != 0
            || !trimmed.All(char.IsAsciiHexDigit))
        {
            return null;
        }

        return trimmed.ToLowerInvariant();
    }

    /// <summary>True for none, or an absolute http(s) address without user info, query or fragment.</summary>
    public static bool IsValidInstanceUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        var trimmed = url.Trim();
        return trimmed.Length <= MaxInstanceUrlLength
            && Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && uri.Scheme is "https" or "http"
            && string.IsNullOrEmpty(uri.UserInfo)
            && string.IsNullOrEmpty(uri.Query)
            && string.IsNullOrEmpty(uri.Fragment);
    }
}
