// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.WallTraining;

namespace Blocwerk.Web.WallTraining;

/// <summary>
/// What a page load does with the guest cookie: a visit to Wall Training keeps the guest and renews the cookie,
/// signed in or not. Signing in moves nothing by itself; the Wall Training page asks. A cookie whose guest is gone is removed, and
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
        if (http.User.Identity?.IsAuthenticated != true && TrainingGuestCookie.IsDeclined(http))
        {
            TrainingGuestCookie.ForgetDecline(http);
        }

        if (!http.Request.Path.StartsWithSegments("/wall-training", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (await guests.VisitAsync(secret, http.RequestAborted))
        {
            TrainingGuestCookie.Write(http, secret);
        }
        else
        {
            TrainingGuestCookie.Delete(http);
        }
    }
}
