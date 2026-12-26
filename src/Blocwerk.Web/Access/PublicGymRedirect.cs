// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;

namespace Blocwerk.Web.Access;

/// <summary>
/// Leads somebody who is not signed in from the gyms, a gym, a section or a boulder to its static page for visitors.
/// The signed-in pages need an account, so this has to run before authorization, which would send them to the sign-in.
/// </summary>
public sealed class PublicGymRedirect(RequestDelegate next)
{
    /// <summary>Redirects a signed-out read of a gym's page, else runs the rest of the pipeline. It asks no database.</summary>
    /// <param name="context">The request.</param>
    /// <param name="kiosk">Tells a tablet or a visitor from a stranger.</param>
    /// <param name="publicWalls">The instance switch.</param>
    /// <returns>A task that completes with the request.</returns>
    public async Task InvokeAsync(HttpContext context, IKioskContext kiosk, PublicWallsSwitch publicWalls)
    {
        if (publicWalls.Enabled && GymTarget(context) is { } page && await PublicWallRedirect.IsStrangerAsync(context, kiosk))
        {
            context.Response.Redirect(page);
            return;
        }

        await next(context);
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
}
