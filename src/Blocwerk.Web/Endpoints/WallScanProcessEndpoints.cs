// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Http.Features;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// Processing a received scan (<c>docs/scan-processing.md</c>, "Admin routes"): start (or retry), the job's bundle, and a
/// result packed by hand. The same policy as the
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
        group.MapGet("{scanId:guid}/job", JobAsync);
        group.MapPut("{scanId:guid}/result", ResultAsync);
    }

    /// <summary>The scan's current job bundle (<c>job.json</c> and <c>model.json</c>), to run the pipeline by hand.</summary>
    internal static async Task<IResult> JobAsync(Guid wallId, Guid scanId, IWallScanProcessService processing, CancellationToken ct)
    {
        try
        {
            var (path, jobId) = await processing.JobBundleAsync(wallId, scanId, ct);
            return Results.File(path, "application/zip", $"scan-job-{jobId:N}.zip");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException or UserFacingException)
        {
            return await RunAsync<object>(() => throw ex);
        }
    }

    /// <summary>A result zip packed by hand for the scan's current job (raw body, <c>Content-Type: application/zip</c>).</summary>
    internal static Task<IResult> ResultAsync(Guid wallId, Guid scanId, HttpContext http, IWallScanProcessService processing, CancellationToken ct)
    {
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = ScanResultNames.MaxZipBytes + 1;
        }

        return RunAsync(
            () => http.Request.ContentType?.Split(';')[0].Trim() is "application/zip" or "application/octet-stream"
                ? processing.UploadResultAsync(wallId, scanId, http.Request.Body, ct)
                : throw new ScanUploadException(StatusCodes.Status415UnsupportedMediaType, "Send the result zip with Content-Type: application/zip."),
            outcome => outcome.Status == WallCaptureStatus.Importing ? Results.Accepted(value: outcome) : Results.Ok(outcome));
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
            var jobId = await processing.StartAsync(wallId, scanId, body?.Photos, ct);
            return new { jobId, runner = await processing.RunnerAvailabilityAsync(wallId, ct) };
        });

    internal static async Task<IResult> RunAsync<T>(Func<Task<T>> action, Func<T, IResult>? answer = null)
    {
        try
        {
            var value = await action();
            return answer is null ? Results.Ok(value) : answer(value);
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
