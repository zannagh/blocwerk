// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;

namespace Blocwerk.Authentication.Services;

/// <summary>A web sign-in whose password was right and which waits for the six-digit code, as its signed cookie carries it.</summary>
/// <param name="UserId">The account.</param>
/// <param name="SessionsEndedAt">The account's <see cref="Core.Entities.User.SessionsEndedAt"/> when the password was checked.</param>
/// <param name="ReturnUrl">Where to go afterwards, or null. Not checked here.</param>
/// <param name="IsPersistent">Whether "Keep me signed in" was ticked.</param>
/// <param name="Attempts">How many wrong codes were entered.</param>
public sealed record TotpPending(Guid UserId, DateTimeOffset? SessionsEndedAt, string? ReturnUrl, bool IsPersistent, int Attempts = 0)
{
    private const int Parts = 6;

    /// <summary>The text to protect.</summary>
    /// <param name="expiresAt">Until when it counts.</param>
    /// <returns>The text.</returns>
    public string Write(DateTimeOffset expiresAt) => string.Join(
        '|',
        UserId.ToString("N"),
        Uri.EscapeDataString(ReturnUrl ?? string.Empty),
        expiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
        Attempts.ToString(CultureInfo.InvariantCulture),
        IsPersistent ? "1" : "0",
        SessionsEndedAt?.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) ?? string.Empty);

    /// <summary>Reads what <see cref="Write"/> wrote.</summary>
    /// <param name="text">The text, already unprotected.</param>
    /// <param name="now">The time.</param>
    /// <returns>The sign-in, or null when the text is malformed or too old.</returns>
    public static TotpPending? Read(string text, DateTimeOffset now)
    {
        var parts = text.Split('|');
        if (parts.Length != Parts
            || !Guid.TryParseExact(parts[0], "N", out var userId)
            || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var expiresAt)
            || !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var attempts)
            || DateTimeOffset.FromUnixTimeSeconds(expiresAt) < now)
        {
            return null;
        }

        DateTimeOffset? endedAt = null;
        if (parts[5].Length > 0)
        {
            if (!long.TryParse(parts[5], NumberStyles.None, CultureInfo.InvariantCulture, out var ended))
            {
                return null;
            }

            endedAt = DateTimeOffset.FromUnixTimeMilliseconds(ended);
        }

        var returnUrl = Uri.UnescapeDataString(parts[1]);
        return new TotpPending(userId, endedAt, returnUrl.Length > 0 ? returnUrl : null, parts[4] == "1", attempts);
    }
}
