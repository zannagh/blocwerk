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
