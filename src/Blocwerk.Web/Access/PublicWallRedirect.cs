// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;

namespace Blocwerk.Web.Access;

/// <summary>
/// Keeps secondary pages of a public wall on the static fallback for signed-out visitors.
/// The four read-only views decide their own grants on each load.
/// </summary>
public sealed partial class PublicWallRedirect(RequestDelegate next)
{
    /// <summary>Redirects the request when it is a signed-out page read of a public wall, else runs the rest of the pipeline.</summary>
    /// <param name="context">The request.</param>
    /// <param name="kiosk">Tells a tablet or a visitor from a stranger.</param>
    /// <param name="publicWalls">The instance switch.</param>
    /// <param name="publicReads">Public-only contexts, to ask whether the wall is public now.</param>
    /// <param name="publicSet">Which walls are public now, shared by every request (one query every few seconds).</param>
    /// <returns>A task that completes with the request.</returns>
    public async Task InvokeAsync(
        HttpContext context, IKioskContext kiosk, PublicWallsSwitch publicWalls, PublicOnlyDbContextFactory publicReads, Endpoints.PublicWallSet publicSet)
    {
        // The gyms and one gym: somebody not signed in reads the static pages; adding a gym still asks them to sign in.
        if (publicWalls.Enabled && GymTarget(context) is { } gyms && await IsStrangerAsync(context, kiosk))
        {
            context.Response.Redirect(gyms);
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

    // A GET of a wall's page or one of its pages, not a share link's (those have their own path and stay as they are).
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

    internal static string? GymTarget(HttpContext context)
    {
        var parts = (context.Request.Path.Value ?? string.Empty).Trim('/').Split('/');
        if (!HttpMethods.IsGet(context.Request.Method) || parts.Length > 2 || !parts[0].Equals("gyms", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return parts.Length == 1 ? "/public/gyms" : Guid.TryParse(parts[1], out var gymId) ? $"/public/gyms/{gymId}" : null;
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
}
