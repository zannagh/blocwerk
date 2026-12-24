// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Contracts.Assets;
using Blocwerk.Core.Assets.Partition;

namespace Blocwerk.Web;

/// <summary>
/// Takes the remembered page (<see cref="LastPageRedirect.CookieName"/>) from a browser as soon as it opens a page as
/// somebody else than the account that left it: signed out, signed out everywhere, a session that ran out, another
/// account, a kiosk tablet, a visitor, or a value from before accounts were noted in it.
/// </summary>
/// <remarks>
/// On the server and on every page, since not all pages load prefs.js: the start page and the sign-in page may answer
/// with a redirect only.
/// </remarks>
/// <param name="next">The rest of the pipeline.</param>
public sealed class LastPageCookieMiddleware(RequestDelegate next)
{
    /// <summary>Clears the cookie when it is not the reader's, then runs the rest of the pipeline.</summary>
    /// <param name="context">The request.</param>
    /// <param name="partitions">Says whose page this is.</param>
    /// <returns>A task that completes with the request.</returns>
    public async Task InvokeAsync(HttpContext context, ICachePartitionResolver partitions)
    {
        if (IsPageLoad(context.Request)
            && context.Request.Cookies.TryGetValue(LastPageRedirect.CookieName, out var stored)
            && await PartitionAsync(context, partitions) is { } partition
            && LastPageRedirect.TargetFor(stored, partition) is null)
        {
            context.Response.Cookies.Delete(LastPageRedirect.CookieName);
        }

        await next(context);
    }

    private static bool IsPageLoad(HttpRequest request) =>
        HttpMethods.IsGet(request.Method) && request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase);

    // Null when it cannot be said: the server failed, or the browser is about to get its new session cookie. The start page
    // follows the value for its own account only, so keeping it until the next page gives nothing away.
    private static async Task<string?> PartitionAsync(HttpContext context, ICachePartitionResolver partitions)
    {
        if (SessionRenewal.AwaitedOf(context) is not null)
        {
            return null;
        }

        try
        {
            var partition = await partitions.ResolveAsync();
            return partition == CachePartitions.Unknown ? null : partition;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
