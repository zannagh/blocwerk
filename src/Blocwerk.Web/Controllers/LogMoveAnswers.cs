// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.Activities;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>One answer for moving a tick and moving a climb by grade.</summary>
internal static class LogMoveAnswers
{
    /// <summary>The refusal of a body without a time.</summary>
    public const string AtMissingMessage = "at is required.";

    /// <summary>The answer when the climb is not the caller's or does not exist.</summary>
    public const string NotFoundMessage = "Climb not found.";

    /// <summary>Checks the body, moves the climb and answers; refusals as the gym routes give them.</summary>
    /// <param name="request">The body.</param>
    /// <param name="move">The move, with the checked time.</param>
    /// <returns>200 with what moved, 400, 403, 404, or 409 when it kept losing to another change.</returns>
    public static Task<IActionResult> RunAsync(MoveLogRequest? request, Func<LogTime, Task<LogMoved?>> move)
    {
        if (request?.At is not { } at)
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, AtMissingMessage));
        }

        return GymAnswers.RunOwnAsync(async () =>
        {
            try
            {
                return await move(new LogTime(at, request.TimeIsWallClock)) is { } moved
                    ? new OkObjectResult(MovedLogResponse.Of(moved))
                    : DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, NotFoundMessage);
            }
            catch (InvalidOperationException ex) when (ex.Message == LogMoveService.BoulderGoneMessage)
            {
                return DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, ex.Message);
            }
            catch (LogMoveConflictException ex)
            {
                return DeviceWallRefusal.Refused(StatusCodes.Status409Conflict, ex.Message);
            }
        });
    }
}
