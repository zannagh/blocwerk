// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary><c>job.json</c>'s <c>holds</c>: the wall's holds with a position on its model, which a scan can be placed by.</summary>
/// <param name="Generation">The wall's current generation.</param>
/// <param name="Items">The holds.</param>
public sealed record ScanJobHolds(int Generation, IReadOnlyList<ScanJobHold> Items)
{
    /// <summary>The live holds (to-be-reviewed ones too, virtual ones not: nothing to see) that have a facet position.</summary>
    internal static async Task<ScanJobHolds> LoadAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        // The caller has checked the admin, who may be a site admin the wall's own filter does not know.
        var generation = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.CurrentGeneration).FirstAsync(ct);
        var live = LiveWallHolds.Query(db, wallId, generation, await LiveWallHolds.LoadPanelIdsAsync(db, wallId, ct));
        var items = await live.AsNoTracking()
            .Where(h => !h.IsVirtual && h.FacetId != null && h.FacetId != "" && h.PlaneAMm != null && h.PlaneBMm != null)
            .OrderBy(h => h.Id)
            .Select(h => new ScanJobHold(h.Id, h.FacetId!, h.PlaneAMm!.Value, h.PlaneBMm!.Value, h.WidthMm, h.HeightMm))
            .ToListAsync(ct);
        return new ScanJobHolds(generation, items);
    }

    internal JsonObject ToJson() => new()
    {
        ["generation"] = Generation,
        ["items"] = new JsonArray(Items.Select(h => (JsonNode)new JsonObject
        {
            ["id"] = h.Id.ToString(), ["facet"] = h.Facet, ["aMm"] = h.AMm, ["bMm"] = h.BMm,
            ["widthMm"] = h.WidthMm, ["heightMm"] = h.HeightMm,
        }).ToArray()),
    };

    internal static ScanJobHolds? Parse(JsonNode? node) => node is null
        ? null
        : new ScanJobHolds(
            (int)node["generation"]!,
            node["items"]!.AsArray().Select(h => new ScanJobHold(
                Guid.Parse((string)h!["id"]!), (string)h["facet"]!, (double)h["aMm"]!, (double)h["bMm"]!,
                (double?)h["widthMm"], (double?)h["heightMm"])).ToList());
}
