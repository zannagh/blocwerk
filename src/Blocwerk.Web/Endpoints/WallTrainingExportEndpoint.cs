// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Export;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// The training download. The zip is written to a temporary file that removes itself, then streamed: a zip writes its
/// table of contents synchronously at the end, which a response body does not allow.
/// </summary>
internal static class WallTrainingExportEndpoint
{
    public static async Task<IResult> DownloadAsync(HttpContext http, [FromServices] ITrainingExportService export, string? since, CancellationToken ct)
    {
        DateTimeOffset? from = null;
        if (!string.IsNullOrWhiteSpace(since))
        {
            if (!DateTimeOffset.TryParse(since, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            {
                return Results.BadRequest("since must be a date and time, for example 2026-12-01T00:00:00Z.");
            }

            from = parsed;
        }

        try
        {
            await export.EnsureAllowedAsync(ct);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or UserFacingException)
        {
            return Results.NotFound();
        }

        var file = new FileStream(
            Path.Combine(Path.GetTempPath(), $"wall-training-{Guid.NewGuid():N}.zip"),
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None,
            81920,
            FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        try
        {
            var summary = await export.WriteAsync(file, from, ct);
            file.Position = 0;
            http.Response.Headers.CacheControl = "private, no-store";
            http.Response.Headers["X-Training-Until"] = summary.Until.ToString("O", CultureInfo.InvariantCulture);
            return Results.Stream(file, "application/zip", $"wall-training-{summary.Until:yyyyMMdd-HHmmss}.zip");
        }
        catch (TrainingRefusedException ex)
        {
            // Another download is being made: nothing was written or stored.
            await file.DisposeAsync();
            return Results.Conflict(ex.Message);
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }
}
