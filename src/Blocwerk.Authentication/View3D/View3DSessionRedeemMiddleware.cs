// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Visits;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Authentication.View3D;

/// <summary>
/// Redeems a 3D view token: a GET of <c>/walls/{id}/3d?vt=…</c> checks the token's signature, wall and deadline, uses
/// its link once (<see cref="View3DSessionStore.RedeemAsync"/>, which also checks the member may still see the wall),
/// sets the 3D view's own cookie (<see cref="View3DGrantCookie"/>, never the visitor link's) and redirects to the page without the token, on the boulder the token
/// was made for. A token that fails any check answers 403 and sets nothing.
/// </summary>
/// <remarks>
/// Redeemed on GET, unlike a visitor link (whose landing page waits for a button so link previews cannot spend it):
/// this token is handed only to the app, lives a minute and is opened at once by its web view.
/// </remarks>
public sealed class View3DSessionRedeemMiddleware(RequestDelegate next)
{
    /// <summary>What a refused token answers.</summary>
    public const string RefusedMessage =
        "This 3D view link has expired or was already used. Open the 3D view again in the Blocwerk app.";

    public async Task InvokeAsync(HttpContext context)
    {
        var token = context.Request.Query[View3DViewerPaths.TokenQueryKey].ToString();
        var wallId = View3DViewerPaths.WallOfPage(context.Request.Path);
        if (string.IsNullOrEmpty(token) || wallId is null || !HttpMethods.IsGet(context.Request.Method))
        {
            await next(context);
            return;
        }

        // Resolved only for a token: every other request (and a host without the 3D services) never needs them.
        var services = context.RequestServices;
        var tokens = services.GetRequiredService<View3DSessionToken>();
        var store = services.GetRequiredService<View3DSessionStore>();
        var grantCookie = services.GetRequiredService<View3DGrantCookie>();
        var logger = services.GetRequiredService<ILogger<View3DSessionRedeemMiddleware>>();
        var claims = tokens.Read(token);
        var now = (context.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        var redemption = claims is not null && claims.WallId == wallId && claims.RedeemBy > now
            ? await store.RedeemAsync(claims.LinkId, token, wallId.Value)
            : null;
        if (redemption is null || redemption.Grant.CreatorId != claims!.UserId)
        {
            logger.LogWarning("3D view token refused for wall {WallId}", wallId);
            await View3DRefusal.WriteAsync(context, RefusedMessage);
            return;
        }

        grantCookie.Write(context, redemption.Grant);
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Redirect(View3DViewerPaths.PageOf(wallId.Value, redemption.BoulderId));
    }
}
