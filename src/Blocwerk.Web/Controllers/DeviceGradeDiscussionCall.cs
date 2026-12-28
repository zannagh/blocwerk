// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>What the wall's and the gym's grade discussion routes share: the write, its refusals, and the answer.</summary>
internal static class DeviceGradeDiscussionCall
{
    /// <summary>Does the write, if there is one, and answers with the discussion as it stands.</summary>
    /// <param name="controller">The route's controller.</param>
    /// <param name="threads">The discussions.</param>
    /// <param name="boulderId">The boulder, already checked against the route.</param>
    /// <param name="lap">The graded number of laps.</param>
    /// <param name="includeClosed">Also the messages of a closed round.</param>
    /// <param name="write">The write, or null for a read.</param>
    /// <param name="ct">Cancels the call.</param>
    public static async Task<IActionResult> AnswerAsync(
        ControllerBase controller, IGradeDisputeThreadService threads, Guid boulderId, int lap, bool includeClosed, Func<Task>? write, CancellationToken ct)
    {
        try
        {
            if (write is not null)
            {
                await write();
            }
        }
        catch (Exception ex) when (ex is not TermsNotAcceptedException && DeviceBoulderActionRefusal.From(ex) is { } refusal)
        {
            return refusal;
        }

        return controller.Ok(new DeviceGradeDiscussion(await threads.GetAsync(boulderId, lap, includeClosed, ct)));
    }

    /// <summary>The answer for a missing or empty text.</summary>
    public static IActionResult TextMissing() =>
        DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, GradeDisputeThreadService.TextMessage);
}
