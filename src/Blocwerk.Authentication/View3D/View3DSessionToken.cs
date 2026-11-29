// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.DataProtection;

namespace Blocwerk.Authentication.View3D;

/// <summary>
/// The token in a 3D view URL (<c>?vt=</c>): link, member, wall, boulder and redeem deadline, protected with Data
/// Protection under a purpose of its own. It is made fresh for each session from random link ids, never from the
/// device key; the server also stores its hash, so it works once (<see cref="Core.Visits.View3DSessionStore"/>).
/// </summary>
public sealed class View3DSessionToken(IDataProtectionProvider provider)
{
    /// <summary>The Data Protection purpose; nothing else is protected with it.</summary>
    public const string Purpose = "blocwerk.view3d.session";

    private const string Version = "v1";

    private readonly IDataProtector protector = provider.CreateProtector(Purpose);

    /// <summary>Signs <paramref name="claims"/> into a URL-safe token.</summary>
    public string Issue(View3DSessionClaims claims) => protector.Protect(
        $"{Version}:{claims.LinkId:N}:{claims.UserId:N}:{claims.WallId:N}:{claims.BoulderId?.ToString("N") ?? string.Empty}"
        + $":{claims.RedeemBy.ToUnixTimeSeconds()}");

    /// <summary>The token's claims, or null for anything this server did not sign, altered or garbled.</summary>
    public View3DSessionClaims? Read(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 1024)
        {
            return null;
        }

        try
        {
            return Parse(protector.Unprotect(token));
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or FormatException)
        {
            return null;
        }
    }

    private static View3DSessionClaims? Parse(string payload)
    {
        var parts = payload.Split(':');
        if (parts.Length != 6
            || parts[0] != Version
            || !Guid.TryParseExact(parts[1], "N", out var linkId)
            || !Guid.TryParseExact(parts[2], "N", out var userId)
            || !Guid.TryParseExact(parts[3], "N", out var wallId)
            || !long.TryParse(parts[5], out var redeemBy))
        {
            return null;
        }

        Guid? boulderId = null;
        if (parts[4].Length > 0)
        {
            if (!Guid.TryParseExact(parts[4], "N", out var boulder))
            {
                return null;
            }

            boulderId = boulder;
        }

        return new View3DSessionClaims(linkId, userId, wallId, boulderId, DateTimeOffset.FromUnixTimeSeconds(redeemBy));
    }
}
