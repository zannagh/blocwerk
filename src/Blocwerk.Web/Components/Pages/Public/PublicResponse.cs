// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>
/// The response headers of the static public pages: never kept, and 404 for a wall or boulder that is not public. The 404 is set
/// as the response starts, not while the page loads: a Razor page that sets it earlier is answered with no body at all, so the
/// visitor would get a blank page instead of "This wall isn't public".
/// </summary>
public static class PublicResponse
{
    /// <summary>Marks the response of a public page.</summary>
    /// <param name="http">The request; null when the page is rendered outside a request.</param>
    /// <param name="found">False when the page shows "isn't public".</param>
    public static void Apply(HttpContext? http, bool found)
    {
        if (http is null)
        {
            return;
        }

        // Never kept: the page may carry a visit's token, and the wall may go private at any moment.
        http.Response.Headers.CacheControl = "no-store";
        if (!found)
        {
            http.Response.OnStarting(() =>
            {
                http.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            });
        }
    }
}
