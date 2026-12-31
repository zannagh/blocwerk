// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.WallTraining;

/// <summary>
/// The answer to "are these photos yours?": the browser's own POST of a signed-in person, never an app's or a key's. The
/// header is what a form on another site cannot send.
/// </summary>
public static class TrainingGuestAnswerEndpoints
{
    public const string MovePath = "/api/wall-training/guest/move";
    public const string NotMinePath = "/api/wall-training/guest/not-mine";

    public static void MapTrainingGuestAnswers(this IEndpointRouteBuilder app)
    {
        app.MapPost(MovePath, MoveAsync).RequireAuthorization().DenyApiKeyPrincipals();
        app.MapPost(NotMinePath, NotMineAsync).RequireAuthorization().DenyApiKeyPrincipals();
    }

    private static async Task<IResult> MoveAsync(
        HttpContext http,
        [FromServices] TrainingGuestService guests,
        [FromServices] ICurrentUserService users,
        [FromServices] IKioskContext kiosk)
    {
        if (!await IsOwnBrowserAsync(http, kiosk) || TrainingGuestCookie.Read(http) is not { } secret)
        {
            return Results.BadRequest();
        }

        var user = await users.GetCurrentUserAsync();
        if (user.IsDeleted)
        {
            return Results.BadRequest();
        }

        try
        {
            await guests.TakeOverAsync(secret, user.Id, http.RequestAborted);
        }
        catch (TrainingRefusedException ex)
        {
            return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status409Conflict);
        }

        TrainingGuestCookie.Delete(http);
        return Results.Ok();
    }

    private static async Task<IResult> NotMineAsync(HttpContext http, [FromServices] IKioskContext kiosk)
    {
        if (!await IsOwnBrowserAsync(http, kiosk))
        {
            return Results.BadRequest();
        }

        TrainingGuestCookie.Decline(http);
        return Results.Ok();
    }

    private static async Task<bool> IsOwnBrowserAsync(HttpContext http, IKioskContext kiosk)
    {
        await kiosk.InitializeAsync();
        return !kiosk.IsKiosk && kiosk.VisitorExpiresAt is null
            && !http.Request.Headers.ContainsKey("Authorization")
            && !ApiKeySessionClaims.IsApiKeySession(http.User)
            && http.Request.Headers.ContainsKey(WallTrainingEndpoints.UploadHeader);
    }
}
