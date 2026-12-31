// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// How the gym routes answer the service's refusals, all as <c>{ message }</c>: 400 for a bad request, 403 for a caller
/// without the role (a suspended account, a kiosk, an account that has not agreed to the rules, somebody who may not take part), 409 for a gym that is listed already, 404 for a gym or a
/// maintainer that is not there, and for a session a climb names that is not the caller's ended one in that place.
/// </summary>
internal static class GymAnswers
{
    /// <summary>The message of a 403 for a caller who does not maintain the gym.</summary>
    public const string MaintainersOnly = "Only the gym's admins can do this.";

    /// <summary>The message of a 403 on the caller's own routes, which have no gym: a suspended or deleted account.</summary>
    public const string AccountRefused = "This account can't do this.";

    /// <summary>The message of a 400 for a climb's type that is none of the three.</summary>
    public const string TypeMessage = "type must be Attempt, Send or Flash.";

    /// <summary>The code of the 400 for a level the gym's table no longer has: read the levels again.</summary>
    public const string LevelsChangedCode = "grade-levels-changed";

    /// <summary>Reads a climb's type by its name, never by its number.</summary>
    public static bool IsType(string? text, out AttemptType type) => Enum.TryParse(text, ignoreCase: true, out type) && !int.TryParse(text, out _);

    /// <summary>As <see cref="RunAsync"/>, for the caller's own routes that have no gym.</summary>
    public static Task<IActionResult> RunOwnAsync(Func<Task<IActionResult>> action) => RunAsync(action, AccountRefused);

    /// <summary>Runs <paramref name="action"/>, turning a known refusal into its answer; <paramref name="refusal"/> is the 403's message.</summary>
    public static async Task<IActionResult> RunAsync(Func<Task<IActionResult>> action, string refusal = MaintainersOnly)
    {
        try
        {
            return await action();
        }
        catch (TermsNotAcceptedException ex)
        {
            return new ObjectResult(new ApiErrorResponse(ex.Message, TermsNotAcceptedException.Code)) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, ex is KioskRestrictedException or GymLimitException ? ex.Message : refusal);
        }
        catch (GymTwinException ex)
        {
            // Not saved: the same body with addAnyway adds it.
            return DeviceWallRefusal.Refused(StatusCodes.Status409Conflict, ex.Message);
        }
        catch (InvalidOperationException ex) when (ex.Message == GymClimberAccess.NotNow)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, ex.Message);
        }
        catch (UserFacingException ex) when (ex.Message == GymGradeLevelService.ChangedMessage)
        {
            return new BadRequestObjectResult(new ApiErrorResponse(ex.Message, LevelsChangedCode));
        }
        catch (Exception ex) when (ex is UserFacingException or ArgumentOutOfRangeException { ParamName: "clientRequestId" })
        {
            // A bad request, and a replay key that is empty or was used for something else: never retried.
            return DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, ex is ArgumentOutOfRangeException key ? key.Message.Split(" (Parameter")[0] : ex.Message);
        }
        catch (InvalidOperationException ex) when (ex.Message is GymService.NotFoundMessage or GymService.MemberNotFoundMessage or GymAscentService.SessionMessage)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, ex.Message);
        }
    }
}
