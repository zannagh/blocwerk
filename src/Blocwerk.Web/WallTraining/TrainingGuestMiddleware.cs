// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;

namespace Blocwerk.Web.WallTraining;

/// <summary>
/// What a page load does with the guest cookie: a visit to Wall Training keeps the guest and renews the cookie, and the
/// first page a signed-in person opens in the same browser moves the guest's photos to their account. A kiosk tablet,
/// a visitor link and a key's session do neither.
/// </summary>
public sealed class TrainingGuestMiddleware(RequestDelegate next, ILogger<TrainingGuestMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext http, TrainingGuestService guests, IKioskContext kiosk, IServiceProvider services)
    {
        if (TrainingGuestCookie.Read(http) is { } secret && IsPageLoad(http.Request))
        {
            await kiosk.InitializeAsync();
            if (!kiosk.IsKiosk && kiosk.VisitorExpiresAt is null)
            {
                await ApplyAsync(http, secret, guests, services);
            }
        }

        await next(http);
    }

    private static bool IsPageLoad(HttpRequest request) =>
        HttpMethods.IsGet(request.Method)
        && request.GetTypedHeaders().Accept.Any(a => a.MediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase));

    private async Task ApplyAsync(HttpContext http, string secret, TrainingGuestService guests, IServiceProvider services)
    {
        if (http.User.Identity?.IsAuthenticated == true)
        {
            await TakeOverAsync(http, secret, guests, services);
        }
        else if (http.Request.Path.StartsWithSegments("/wall-training", StringComparison.OrdinalIgnoreCase))
        {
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

    private async Task TakeOverAsync(HttpContext http, string secret, TrainingGuestService guests, IServiceProvider services)
    {
        if (http.User.IsApiKeyPrincipal() || ApiKeySessionClaims.IsApiKeySession(http.User))
        {
            return;
        }

        try
        {
            var user = await services.GetRequiredService<ICurrentUserService>().GetCurrentUserAsync();
            if (!user.IsDeleted)
            {
                await guests.TakeOverAsync(secret, user.Id, http.RequestAborted);
                TrainingGuestCookie.Delete(http);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or UserFacingException)
        {
            // The cookie stays: the next page tries again.
            logger.LogWarning(ex, "Wall Training: a visitor's photos could not be moved to the account yet.");
        }
    }
}
