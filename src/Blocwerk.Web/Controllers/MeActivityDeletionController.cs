// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services.Activities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>Deleting one of the caller's own activities from the companion app. A linked device key only.</summary>
[ApiController]
[Route("api/v1/me")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MeActivityDeletionController(IActivityDeletionService activities) : ControllerBase
{
    /// <summary>
    /// Deletes an activity with everything logged in it. Cannot be undone. 404 when the caller has no such activity,
    /// whether or not someone else does.
    /// </summary>
    [HttpDelete("activities/{activityId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid activityId, CancellationToken ct) =>
        await activities.DeleteAsync(activityId, ct)
            ? NoContent()
            : NotFound(new ApiErrorResponse("Activity not found."));
}
