// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;

namespace Blocwerk.Web.Access;

/// <summary>
/// Keeps secondary pages of a public wall on the static fallback for signed-out visitors.
/// The four read-only views decide their own grants on each load. A share link of a public wall leads whoever is no member
/// to the same page without the link: the public page names only people who share their info.
/// </summary>
public sealed partial class PublicWallRedirect(RequestDelegate next)
{
    /// <summary>Redirects the request when it is a signed-out page read of a public wall, else runs the rest of the pipeline.</summary>
    /// <param name="context">The request.</param>
    /// <param name="kiosk">Tells a tablet or a visitor from a stranger.</param>
    /// <param name="publicWalls">The instance switch.</param>
    /// <param name="publicReads">Public-only contexts, to ask whether the wall is public now.</param>
    /// <param name="publicSet">Which walls are public now, shared by every request (one query every few seconds).</param>
    /// <param name="reader">Tells a member of the wall from everybody else.</param>
    /// <returns>A task that completes with the request.</returns>
    public async Task InvokeAsync(
        HttpContext context, IKioskContext kiosk, PublicWallsSwitch publicWalls, PublicOnlyDbContextFactory publicReads, Endpoints.PublicWallSet publicSet,
        PublicGuestReader reader)
    {
        // Gyms, sections and boulders: somebody not signed in reads the static pages; adding or changing still asks them to sign in.
        if (publicWalls.Enabled && GymTarget(context) is { } gyms && await IsStrangerAsync(context, kiosk))
        {
            context.Response.Redirect(gyms);
            return;
        }

        if (publicWalls.Enabled && SharedPage(context) is var (sharedWall, page)
            && await publicSet.TakesShareLinksAsync(publicReads, sharedWall) && await IsNoMemberAsync(kiosk, reader, sharedWall))
        {
            context.Response.Redirect(page + context.Request.QueryString);
            return;
        }

        if (publicWalls.Enabled && Target(context) is { } wallId && await IsStrangerAsync(context, kiosk))
        {
            // The shared set of public walls (one query every few seconds for everybody), not a query per request.
            // Not known yet: the caller goes on as before (the wall's own page asks them to sign in).
            if (await publicSet.ContainsAsync(publicReads, wallId) is true)
            {
                context.Response.Redirect($"/public/walls/{wallId}");
                return;
            }
        }

        await next(context);
    }

    internal static bool TryLiveWall(PathString path, out Guid wallId)
    {
        wallId = default;
        var parts = (path.Value ?? string.Empty).Trim('/').Split('/');
        return parts.Length >= 2 && parts[0].Equals("walls", StringComparison.OrdinalIgnoreCase)
            && Guid.TryParse(parts[1], out wallId)
            && (parts.Length == 2
                || (parts.Length == 3 && (parts[2].Equals("3d", StringComparison.OrdinalIgnoreCase)
                    || parts[2].Equals("inventory", StringComparison.OrdinalIgnoreCase)))
                || (parts.Length == 4 && parts[2].Equals("boulders", StringComparison.OrdinalIgnoreCase) && Guid.TryParse(parts[3], out _)));
    }

    // The page a share link shows, without the link. Built from the ids, so nothing of the request's path is sent back.
    private static (Guid Wall, string Page)? SharedPage(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (!(HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            || SharePage().Match(path) is not { Success: true } match || !Guid.TryParse(match.Groups["wall"].Value, out var wallId))
        {
            return null;
        }

        if (!match.Groups["boulder"].Success)
        {
            return (wallId, $"/walls/{wallId}{match.Groups["view"].Value.ToLowerInvariant()}");
        }

        return Guid.TryParse(match.Groups["boulder"].Value, out var boulderId) ? (wallId, $"/walls/{wallId}/boulders/{boulderId}") : null;
    }

    // A tablet stays on its own wall. A visit is to one wall: that wall's page takes it, another wall stays closed to it.
    private static async Task<bool> IsNoMemberAsync(IKioskContext kiosk, PublicGuestReader reader, Guid wallId)
    {
        await kiosk.InitializeAsync();
        return !kiosk.IsKiosk && (kiosk.VisitorExpiresAt is null || kiosk.VisitorWallId == wallId) && await reader.IsNoMemberAsync(wallId);
    }

    // A GET of a wall's page or one of its pages, not a share link's (SharedPage decides about those).
    private static Guid? Target(HttpContext context)
    {
        if (!HttpMethods.IsGet(context.Request.Method) || TryLiveWall(context.Request.Path, out _)
            || WallPage().Match(context.Request.Path.Value ?? string.Empty) is not { Success: true } match
            || match.Value.Contains("/shared/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // The pattern only shapes the path; a value that is no id is no page of a wall, and goes on to the router's 404.
        return Guid.TryParse(match.Groups["wall"].Value, out var wallId) ? wallId : null;
    }

    // The gyms, a gym, a section and a boulder; no other page of a gym. Built from the parsed ids.
    internal static string? GymTarget(HttpContext context)
    {
        var parts = (context.Request.Path.Value ?? string.Empty).Trim('/').Split('/');
        if (!HttpMethods.IsGet(context.Request.Method) || !parts[0].Equals("gyms", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (parts.Length == 1)
        {
            return "/public/gyms";
        }

        if (!Guid.TryParse(parts[1], out var gymId))
        {
            return null;
        }

        if (parts.Length == 2)
        {
            return $"/public/gyms/{gymId}";
        }

        var kind = parts.Length == 4 ? parts[2].ToLowerInvariant() : null;
        return kind is "sections" or "boulders" && Guid.TryParse(parts[3], out var id) ? $"/public/gyms/{gymId}/{kind}/{id}" : null;
    }

    private static async Task<bool> IsStrangerAsync(HttpContext context, IKioskContext kiosk)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            return false;
        }

        await kiosk.InitializeAsync();
        return !kiosk.IsKiosk && kiosk.VisitorExpiresAt is null;
    }

    [GeneratedRegex(
        @"^/walls/(?<wall>[0-9a-fA-F-]{36})(/[^?]*)?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex WallPage();

    [GeneratedRegex(
        @"^/walls/(?<wall>[0-9a-fA-F-]{36})(/boulders/(?<boulder>[0-9a-fA-F-]{36})/shared/[^/]+|/shared/[^/]+(?<view>/3d|/inventory)?)/?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex SharePage();
}
