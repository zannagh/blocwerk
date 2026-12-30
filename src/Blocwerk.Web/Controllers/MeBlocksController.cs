// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The caller's block list for the companion app (<see cref="IUserBlockService"/>). The app filters the shared wall
/// documents by it as well, so a block takes effect at once; the server hides the blocked person's comments, beta videos
/// and activity entries from the caller's own reads.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. Both writes are idempotent: blocking twice keeps the first block, unblocking
/// someone not blocked is a no-op. 404 for a person the caller shares no wall with, 400 for the caller themselves.
/// </remarks>
[ApiController]
[Route("api/v1/me/blocks")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MeBlocksController(IUserBlockService blocks) : ControllerBase
{
    /// <summary>The people the caller blocked, newest first: <c>[{ userId, name, blockedAt }]</c>.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<BlockedPerson>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await blocks.ListAsync(ct));

    /// <summary>Blocks a person; answers the block.</summary>
    [HttpPut("{userId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<BlockedPerson>(StatusCodes.Status200OK)]
    public Task<IActionResult> Block(Guid userId, CancellationToken ct) =>
        ModerationAnswers.RunAsync(async () => Ok(await blocks.BlockAsync(userId, ct)));

    /// <summary>Lifts a block.</summary>
    [HttpDelete("{userId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Unblock(Guid userId, CancellationToken ct) =>
        ModerationAnswers.RunAsync(async () =>
        {
            await blocks.UnblockAsync(userId, ct);
            return NoContent();
        });
}
