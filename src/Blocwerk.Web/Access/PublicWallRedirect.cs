// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;

namespace Blocwerk.Web.Access;

/// <summary>
/// Sends a signed-out visitor of a public wall to its static pages (no circuit, no handler): a wall page or any of its
/// other pages to <c>/public/walls/{w}</c>, a boulder to <c>/public/walls/{w}/boulders/{b}</c>. Signed-in callers,
/// kiosk tablets, visitor-link sessions, share links (their own path) and every wall that is not public now go on as
/// before, so a member keeps the interactive pages and a private wall still asks to sign in.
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
        if (publicWalls.Enabled && Target(context) is { } target && await IsStrangerAsync(context, kiosk))
        {
            // The shared set of public walls (one query every few seconds for everybody), not a query per request.
            // Not known yet: the caller goes on as before (the wall's own page asks them to sign in).
            if (await publicSet.ContainsAsync(publicReads, target.WallId) is true)
            {
                context.Response.Redirect(target.BoulderId is { } boulder
                    ? $"/public/walls/{target.WallId}/boulders/{boulder}"
                    : $"/public/walls/{target.WallId}");
                return;
            }
        }

        await next(context);
    }

    // A GET of a wall's page or one of its pages, not a share link's (those have their own path and stay as they are).
    private static (Guid WallId, Guid? BoulderId)? Target(HttpContext context)
    {
        if (!HttpMethods.IsGet(context.Request.Method) || WallPage().Match(context.Request.Path.Value ?? string.Empty) is not { Success: true } match
            || match.Value.Contains("/shared/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // The pattern only shapes the path; a value that is no id is no page of a wall, and goes on to the router's 404.
        if (!Guid.TryParse(match.Groups["wall"].Value, out var wallId))
        {
            return null;
        }

        return match.Groups["boulder"].Success && match.Groups["rest"].Value.TrimEnd('/').Length == 0
            && Guid.TryParse(match.Groups["boulder"].Value, out var boulderId)
            ? (wallId, boulderId)
            : (wallId, null);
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
        @"^/walls/(?<wall>[0-9a-fA-F-]{36})(/boulders/(?<boulder>[0-9a-fA-F-]{36}))?(?<rest>/[^?]*)?/?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex WallPage();
}
