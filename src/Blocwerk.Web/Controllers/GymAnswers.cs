// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// How the gym routes answer the service's refusals, all as <c>{ message }</c>: 400 for a bad request, 403 for a caller
/// without the role (a suspended account, a kiosk, an account that has not agreed to the rules), 404 for a gym or a
/// maintainer that is not there.
/// </summary>
internal static class GymAnswers
{
    /// <summary>The message of a 403 for a caller who does not maintain the gym.</summary>
    public const string MaintainersOnly = "Only the gym's admins can do this.";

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
            return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, ex is KioskRestrictedException ? ex.Message : refusal);
        }
        catch (Exception ex) when (ex is UserFacingException or ArgumentOutOfRangeException { ParamName: "clientRequestId" })
        {
            // A bad request, and a replay key that is empty or was used for something else: never retried.
            return DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, ex is ArgumentOutOfRangeException key ? key.Message.Split(" (Parameter")[0] : ex.Message);
        }
        catch (InvalidOperationException ex) when (ex.Message is GymService.NotFoundMessage or GymService.MemberNotFoundMessage)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, ex.Message);
        }
    }
}
