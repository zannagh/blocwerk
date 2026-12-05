// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// Processing a received scan (<c>docs/scan-processing.md</c>, "Admin routes"): start (or retry). The same policy as the
/// upload (a signed-in browser user or a personal key with write access); <see cref="IWallScanProcessService"/> admits
/// only the wall's owner and admins and administrators of the installation, never a kiosk.
/// </summary>
public static class WallScanProcessEndpoints
{
    public static void MapWallScanProcessing(this WebApplication app)
    {
        var group = app.MapGroup(WallScanEndpoints.Prefix)
            .RequireAuthorization(BlocwerkPolicies.HumanOrUserApiKey)
            .DisableAntiforgery()
            .RequireWallScanRateLimit();
        group.MapPost("{scanId:guid}/process", StartAsync);
    }

    internal static Task<IResult> StartAsync(
        Guid wallId, Guid scanId, HttpContext http, IWallScanProcessService processing, CancellationToken ct) =>
        RunAsync(async () =>
        {
            if (http.Request.ContentLength is > 0 && !http.Request.HasJsonContentType())
            {
                throw new ScanUploadException(StatusCodes.Status415UnsupportedMediaType, "Send this request with Content-Type: application/json.");
            }

            var body = http.Request.ContentLength is > 0
                ? await http.Request.ReadFromJsonAsync<ScanProcessRequest>(ct)
                : null;
            return new { jobId = await processing.StartAsync(wallId, scanId, body?.Photos, ct) };
        });

    internal static async Task<IResult> RunAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return Results.Ok(await action());
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            return Error(StatusCodes.Status403Forbidden, "Only the wall's owner and admins may process scans, and not from a wall tablet.");
        }
        catch (ScanUploadException ex)
        {
            return Error(ex.StatusCode, ex.Message, ex.Problems);
        }
        catch (JsonException ex)
        {
            return Error(StatusCodes.Status400BadRequest, $"The body is not readable JSON: {ex.Message}");
        }
        catch (BadHttpRequestException ex)
        {
            return Error(ex.StatusCode, "The upload was interrupted or too large.");
        }
        catch (UserFacingException ex)
        {
            return Error(StatusCodes.Status409Conflict, ex.Message);
        }
    }

    private static IResult Error(int status, string message, IReadOnlyList<string>? problems = null) =>
        Results.Json(new ScanErrorResponse(message, problems ?? []), statusCode: status);
}
