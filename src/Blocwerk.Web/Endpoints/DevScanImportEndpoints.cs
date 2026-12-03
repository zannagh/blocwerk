// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.ScanImport;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// DEVELOPMENT-ONLY, EXPERIMENTAL. Imports the offline scan pipeline's output folder as a new wall next to the source
/// wall (<see cref="ScanPipelineImporter"/>), and seeds a local wall with an exported wall model folder
/// (<see cref="WallModelExportSeeder"/>). Folders are paths on this machine. Mapped only in Development, no auth,
/// like the other dev harnesses.
/// </summary>
internal static class DevScanImportEndpoints
{
    public static void MapDevScanImport(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/dev/walls/{wallId:guid}/scan-import", ImportAsync);
        endpoints.MapPost("/api/dev/walls/{wallId:guid}/scan-update", UpdateAsync);
        endpoints.MapPost("/api/dev/walls/{wallId:guid}/model-export-seed", SeedAsync);
    }

    private static async Task<IResult> ImportAsync(
        Guid wallId,
        [FromQuery] string folder,
        [FromQuery] string? label,
        [FromQuery] bool? detect,
        [FromQuery] double? mmPerPx,
        [FromQuery] bool? renders,
        [FromServices] ScanPipelineImporter importer,
        CancellationToken ct)
    {
        try
        {
            var request = new ScanImportRequest(wallId, folder, label ?? "scan", detect ?? true, mmPerPx ?? 1.0, UseRenders: renders ?? true);
            return Results.Json(await importer.ImportAsync(request, ct));
        }
        catch (InvalidOperationException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>Stages the scan's photos (<c>photo=NAME:col:row</c>, repeated) as an update of the wall itself, as its owner.</summary>
    private static async Task<IResult> UpdateAsync(
        Guid wallId, [FromQuery] string folder, [FromQuery] string[] photo, HttpContext http, [FromServices] ScanUpdateImporter importer, CancellationToken ct)
    {
        if (await DevWallUpdateSupport.BuildServiceAsync(http, wallId) is not { } run)
        {
            return Results.NotFound(new { error = "Wall not found." });
        }

        try
        {
            var positions = photo.Select(p => p.Split(':')).ToDictionary(p => p[0], p => (int.Parse(p[1]), int.Parse(p[2])));
            return Results.Json(new { refreshId = await importer.ImportAsync(wallId, folder, positions, run.Service, run.OwnerId, ct) });
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or FormatException or IndexOutOfRangeException or Blocwerk.Core.Services.UserFacingException)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    }

    private static async Task<IResult> SeedAsync(
        Guid wallId, [FromQuery] string folder, [FromServices] WallModelExportSeeder seeder, CancellationToken ct)
    {
        try
        {
            return Results.Json(new { modelId = await seeder.SeedAsync(wallId, folder, ct) });
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Text.Json.JsonException)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    }
}
