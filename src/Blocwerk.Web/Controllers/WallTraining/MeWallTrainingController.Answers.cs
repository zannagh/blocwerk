// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>How the Wall Training routes answer the services' results and refusals.</summary>
public sealed partial class MeWallTrainingController
{
    /// <summary>The project, or a bare 404 for one that is not the caller's (or gone).</summary>
    private async Task<IActionResult> DetailAsync(Guid projectId, CancellationToken ct) =>
        await projects.GetAsync(projectId, ct) is { } detail ? Ok(DeviceTrainingProject.From(detail)) : NotFound();

    /// <summary>
    /// A change the service answers true or false: true answers the project; false is 404 for a project that is not the
    /// caller's and 409 for one that can no longer be changed, as the web says.
    /// </summary>
    private Task<IActionResult> ChangeAsync(Guid projectId, Func<Task<bool>> change, CancellationToken ct) => RunAsync(async () =>
    {
        if (await change())
        {
            return await DetailAsync(projectId, ct);
        }

        return await projects.GetAsync(projectId, ct) is null
            ? NotFound()
            : Conflict(new ApiErrorResponse(NoLongerChangeable));
    });

    /// <summary>
    /// The services' refusals: the photo or the statement 400, switched off, another session kind or another refusal of
    /// the account 403 (as the web), anything else a logged 500 that never echoes the exception.
    /// </summary>
    private async Task<IActionResult> RunAsync(Func<Task<IActionResult>> call)
    {
        try
        {
            return await call();
        }
        catch (TrainingRefusedException ex)
        {
            return BadRequest(new ApiErrorResponse(ex.Message));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(ex.Message));
        }
        catch (Exception ex) when (ex is KioskRestrictedException or ApiKeySessionRestrictedException)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse("Wall Training is not available here."));
        }
        catch (UserFacingException ex)
        {
            // As the web's routes answer it (WallTrainingEndpoints): refused for this account, not a bad request.
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(ex.Message));
        }
        catch (BadHttpRequestException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "A Wall Training request from the app failed");
            return StatusCode(StatusCodes.Status500InternalServerError, new ApiErrorResponse(UserFacingException.GenericMessage));
        }
    }
}
