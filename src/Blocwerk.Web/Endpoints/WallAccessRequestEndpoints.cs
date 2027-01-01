// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Public;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// Request Access on the web: a signed-in person asks to join a public wall, and the wall's admins read the queue and decide.
/// A signed-in cookie user only (never an API key, never an anonymous caller: the pipeline answers those 401 before any of
/// this runs), under a per-address limit. Every refusal is the service's, so the web page and the device routes agree.
/// </summary>
/// <remarks>
/// A JSON body, so no form antiforgery; the auth cookie is SameSite=Lax, so another site cannot post with it. The routes sit
/// outside <c>/api/walls/{w}</c> on purpose: that prefix is the one anonymous readers may call.
/// </remarks>
public static class WallAccessRequestEndpoints
{
    /// <summary>The caller's own standing (GET) and a new request (POST).</summary>
    public const string Route = "/api/access-requests/{wallId:guid}";

    /// <summary>The wall's pending requests, for its admins.</summary>
    public const string PendingRoute = "/api/access-requests/{wallId:guid}/pending";

    /// <summary>An admin's decision on one request.</summary>
    public const string DecisionRoute = "/api/access-requests/{wallId:guid}/{requestId:guid}/decision";

    public static void MapWallAccessRequests(this WebApplication app)
    {
        app.MapGet(Route, async (Guid wallId, [FromServices] IWallAccessRequestService requests, CancellationToken ct) =>
                Answer(await AccessRequestHttp.RunAsync(async () => AccessRequestHttp.Answer(await requests.MyStateAsync(wallId, ct)))))
            .Secured();
        app.MapPost(Route, async (Guid wallId, [FromBody] AccessRequestBody? body, [FromServices] IWallAccessRequestService requests, CancellationToken ct) =>
                Answer(await AccessRequestHttp.RunAsync(
                    async () => AccessRequestHttp.Answer(await requests.RequestAsync(wallId, body?.Note, body?.ShownName, body?.ShowsAccount == true, ct)))))
            .Secured();
        app.MapGet(PendingRoute, async (Guid wallId, [FromServices] IWallAccessRequestService requests, CancellationToken ct) =>
                Answer(await AccessRequestHttp.RunAsync(() => requests.PendingAsync(wallId, ct))))
            .Secured();
        app.MapPost(DecisionRoute, async (
                Guid wallId, Guid requestId, [FromBody] AccessRequestDecisionBody? body, [FromServices] IWallAccessRequestService requests, CancellationToken ct) =>
                AccessRequestHttp.ActionOf(body?.Action) is not { } action
                    ? Results.BadRequest(new ApiErrorResponse("action must be approve, approveAsGuest, decline or declineAndBlock."))
                    : Answer(await AccessRequestHttp.RunAsync(async () =>
                    {
                        await requests.DecideAsync(wallId, requestId, action, ct);
                        return new { };
                    })))
            .Secured();
    }

    private static IResult Answer((int Status, object? Body) answer) =>
        answer.Body is null ? Results.StatusCode(answer.Status) : Results.Json(answer.Body, statusCode: answer.Status);

    private static RouteHandlerBuilder Secured(this RouteHandlerBuilder route) =>
        route.RequireAuthorization().DenyApiKeyPrincipals().RequireRateLimiting(AccessRequestRateLimit.Policy).AddEndpointFilter(NotStored);

    // Answers with names and addresses stay in no cache.
    private static ValueTask<object?> NotStored(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        return next(context);
    }
}
