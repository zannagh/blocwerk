// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Public;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Request Access for the companion app, through <see cref="IWallAccessRequestService"/>, so the web's rules hold: a signed-in
/// person asks to join a wall that is public now, and the wall's admins read the queue and decide. A linked device key only,
/// never cached. While the instance switch for public walls is off, or for a wall that is not public, every route is a bare 404.
/// </summary>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/access-requests")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceAccessRequestsController(IWallAccessRequestService requests) : ControllerBase
{
    /// <summary>The caller's own standing with the wall.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [EnableRateLimiting(AccessRequestRateLimit.Policy)]
    [ProducesResponseType<AccessRequestStateResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid wallId, CancellationToken ct) =>
        Reply(await AccessRequestHttp.RunAsync(async () => AccessRequestHttp.Answer(await requests.MyStateAsync(wallId, ct))));

    /// <summary>Asks to join the wall, with an optional note.</summary>
    [HttpPost]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<AccessRequestStateResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Post(Guid wallId, [FromBody] AccessRequestBody? body, CancellationToken ct) =>
        Reply(await AccessRequestHttp.RunAsync(
            async () => AccessRequestHttp.Answer(await requests.RequestAsync(wallId, body?.Note, body?.ShownName, body?.ShowsAccount == true, ct))));

    /// <summary>The wall's pending requests; its admins only.</summary>
    [HttpGet("pending")]
    [DeviceKeySyncRateLimit]
    [EnableRateLimiting(AccessRequestRateLimit.Policy)]
    [ProducesResponseType<IReadOnlyList<AccessRequestItem>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Pending(Guid wallId, CancellationToken ct) =>
        Reply(await AccessRequestHttp.RunAsync(() => requests.PendingAsync(wallId, ct)));

    /// <summary>Decides a pending request; the wall's admins only.</summary>
    [HttpPost("{requestId:guid}/decision")]
    [DeviceKeyWriteRateLimit]
    public async Task<IActionResult> Decide(Guid wallId, Guid requestId, [FromBody] AccessRequestDecisionBody? body, CancellationToken ct)
    {
        if (AccessRequestHttp.ActionOf(body?.Action) is not { } action)
        {
            return BadRequest(new ApiErrorResponse("action must be approve, approveAsGuest, decline or declineAndBlock."));
        }

        return Reply(await AccessRequestHttp.RunAsync(async () =>
        {
            await requests.DecideAsync(wallId, requestId, action, ct);
            return new { };
        }));
    }

    /// <summary>The accounts that may not ask this wall again, last blocked first; the wall's admins only.</summary>
    [HttpGet("blocked")]
    [DeviceKeySyncRateLimit]
    [EnableRateLimiting(AccessRequestRateLimit.Policy)]
    [ProducesResponseType<IReadOnlyList<BlockedRequesterItem>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Blocked(Guid wallId, CancellationToken ct) =>
        Reply(await AccessRequestHttp.RunAsync(() => requests.BlockedAsync(wallId, ct)));

    /// <summary>Takes a block back, so the account may ask again; one that is not blocked (any more) is no error. The wall's admins only.</summary>
    [HttpPost("{requestId:guid}/unblock")]
    [DeviceKeyWriteRateLimit]
    public async Task<IActionResult> Unblock(Guid wallId, Guid requestId, CancellationToken ct) =>
        Reply(await AccessRequestHttp.RunAsync(async () =>
        {
            await requests.UnblockAsync(wallId, requestId, ct);
            return new { };
        }));

    private IActionResult Reply((int Status, object? Body) answer) =>
        answer.Body is null ? StatusCode(answer.Status) : StatusCode(answer.Status, answer.Body);
}
