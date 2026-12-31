// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.WallTraining;

namespace Blocwerk.Web.WallTraining;

/// <summary>
/// What a page load does with the guest cookie: a visitor's visit to Wall Training keeps the guest and renews the
/// cookie. Signing in moves nothing by itself; the Wall Training page asks. A cookie whose guest is gone is removed, and
/// a page opened with nobody signed in forgets an earlier "Not mine". Kiosk tablets and visitor links do none of it.
/// </summary>
public sealed class TrainingGuestMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, TrainingGuestService guests, IKioskContext kiosk)
    {
        if (TrainingGuestCookie.Read(http) is { } secret && IsPageLoad(http.Request))
        {
            await kiosk.InitializeAsync();
            if (!kiosk.IsKiosk && kiosk.VisitorExpiresAt is null)
            {
                await ApplyAsync(http, secret, guests);
            }
        }

        await next(http);
    }

    private static bool IsPageLoad(HttpRequest request) =>
        HttpMethods.IsGet(request.Method) && !request.Headers.ContainsKey("Authorization")
        && request.GetTypedHeaders().Accept.Any(a => a.MediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase));

    private static async Task ApplyAsync(HttpContext http, string secret, TrainingGuestService guests)
    {
        var signedIn = http.User.Identity?.IsAuthenticated == true;
        if (!signedIn && TrainingGuestCookie.IsDeclined(http))
        {
            TrainingGuestCookie.ForgetDecline(http);
        }

        if (!http.Request.Path.StartsWithSegments("/wall-training", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // A signed-in person's page load is no visit of the visitor: it renews nothing.
        var known = signedIn
            ? await guests.PhotoCountAsync(secret, http.RequestAborted) is not null
            : await guests.VisitAsync(secret, http.RequestAborted);
        if (!known)
        {
            TrainingGuestCookie.Delete(http);
        }
        else if (!signedIn)
        {
            TrainingGuestCookie.Write(http, secret);
        }
    }
}
