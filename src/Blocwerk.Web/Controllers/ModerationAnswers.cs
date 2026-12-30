// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// How the report and moderation routes answer the services' refusals: 400 for a bad request, 403 for a caller without
/// the role (or a kiosk, or a guest), 404 for what the caller cannot see, 429 past the daily report limit, all as
/// <c>{ message }</c>.
/// </summary>
internal static class ModerationAnswers
{
    /// <summary>The message of a 403 for a caller who administers neither the wall nor the installation.</summary>
    public const string AdminsOnly = "Only admins can do this.";

    private static readonly string[] NotFound =
        ["Content not found", ContentReportService.ReportNotFoundMessage, "User not found", "Comment not found"];

    /// <summary>Whether a service says that the caller cannot see what they asked for, or that it is gone.</summary>
    public static bool IsGone(Exception ex) => ex is InvalidOperationException && NotFound.Contains(ex.Message);

    /// <summary>Runs <paramref name="action"/>, turning a known refusal into its answer; <paramref name="refusal"/> is the 403's message.</summary>
    public static async Task<IActionResult> RunAsync(Func<Task<IActionResult>> action, string refusal = AdminsOnly)
    {
        try
        {
            return await action();
        }
        catch (ContentReportLimitException ex)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status429TooManyRequests, ex.Message);
        }
        catch (GuestReadOnlyException)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, GuestReadOnlyException.Refusal);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, ex is KioskRestrictedException ? ex.Message : refusal);
        }
        catch (UserFacingException ex)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, ex.Message);
        }
        catch (InvalidOperationException ex) when (IsGone(ex))
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, ex.Message);
        }
    }

    /// <summary>Reads <c>?status=</c>: <c>open</c> (or nothing) lists open reports, <c>all</c> every report.</summary>
    public static bool? OpenOnly(string? status) => status?.ToLowerInvariant() switch
    {
        null or "" or "open" => true,
        "all" => false,
        _ => null,
    };
}
