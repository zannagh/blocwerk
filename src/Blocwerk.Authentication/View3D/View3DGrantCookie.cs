// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Visits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.View3D;

/// <summary>
/// The 3D view's own cookie (<c>blocwerk-view3d</c>): a <see cref="WallVisitScope.View3D"/> grant, apart from the
/// visitor link's <c>blocwerk-visit</c>, which it never reads or writes. KioskContext honours it only on the paths
/// <see cref="View3DViewerPaths"/> allows for its wall; everywhere else the browser is simply anonymous.
/// </summary>
/// <remarks>
/// Path <c>/</c>, because the page, its data under <c>/api/walls/{id}</c> and the circuit under <c>/_blazor</c> all
/// need it; what it opens is decided by path on the server, not by the cookie's path.
/// </remarks>
public sealed class View3DGrantCookie(IDataProtectionProvider provider)
{
    /// <summary>The cookie name.</summary>
    public const string Name = "blocwerk-view3d";

    private const string Purpose = "blocwerk.view3d.grant";
    private const string Version = "v1";

    private readonly IDataProtector protector = provider.CreateProtector(Purpose);

    /// <summary>Writes <paramref name="grant"/> onto the response: HttpOnly, Secure, SameSite=Lax, until it ends.</summary>
    public void Write(HttpContext context, VisitGrant grant)
    {
        var payload = protector.Protect(
            $"{Version}:{grant.LinkId:N}:{grant.WallId:N}:{grant.RedemptionId:N}:{grant.ExpiresAt.ToUnixTimeSeconds()}"
            + $":{grant.CreatorId ?? Guid.Empty:N}");
        context.Response.Cookies.Append(Name, payload, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            Path = "/",
            Expires = grant.ExpiresAt,
        });
    }

    /// <summary>The grant on the request, or null when there is none or it is unreadable.</summary>
    public VisitGrant? Read(HttpContext? context)
    {
        if (context is null || !context.Request.Cookies.TryGetValue(Name, out var value) || string.IsNullOrEmpty(value))
        {
            return null;
        }

        try
        {
            return Parse(protector.Unprotect(value));
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static VisitGrant? Parse(string payload)
    {
        var parts = payload.Split(':');
        if (parts.Length != 6
            || parts[0] != Version
            || !Guid.TryParseExact(parts[1], "N", out var linkId)
            || !Guid.TryParseExact(parts[2], "N", out var wallId)
            || !Guid.TryParseExact(parts[3], "N", out var redemptionId)
            || !long.TryParse(parts[4], out var expires)
            || !Guid.TryParseExact(parts[5], "N", out var creatorId))
        {
            return null;
        }

        return new VisitGrant(
            linkId, wallId, redemptionId, DateTimeOffset.FromUnixTimeSeconds(expires), WallVisitScope.View3D, creatorId);
    }
}
