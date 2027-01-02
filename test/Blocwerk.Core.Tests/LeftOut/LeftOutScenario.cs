// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Tests.Scan.Processing;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.LeftOut;

/// <summary>
/// A wall in use whose first model a scan made and an admin confirmed without its unsure piece "u0": the sample's two
/// surfaces with their segments, cameras so that sizes can be made exact, and one hold placed on the main surface.
/// </summary>
internal sealed class LeftOutScenario
{
    private LeftOutScenario(Guid modelId, Guid holdId) => (ModelId, HoldId) = (modelId, holdId);

    public Guid ModelId { get; }

    public Guid HoldId { get; }

    public CorrectionFollowUpQueue Queue { get; } = new();

    /// <summary>The sample with two cameras of the markerless fixture.</summary>
    public static string Model => ScanCreatedModelSample.With(root =>
        root["cameras"] = new System.Text.Json.Nodes.JsonArray(MarkerlessFixture.Camera("p01", 500, 800), MarkerlessFixture.Camera("p02", 1500, 800)));

    public static async Task<LeftOutScenario> SeedAsync(WallTestHarness h, string? json = null)
    {
        var (modelId, _) = await GeometryCorrectionFixture.SeedAsync(h, json ?? Model);
        await using var db = h.CreateContext();
        db.WallSegments.AddRange(ScanModelEdits.Segments(h.WallId, WallGeometryDocument.Parse(json ?? Model), 30));
        var hold = new Hold
        {
            WallId = h.WallId, X = 0.2, Y = 0.3, Radius = 0.01, FacetId = "0", PlaneAMm = 400, PlaneBMm = 900, WidthMm = 60, HeightMm = 45,
        };
        db.Holds.Add(hold);
        await db.SaveChangesAsync();
        return new LeftOutScenario(modelId, hold.Id);
    }

    /// <summary>Enough placed holds on the main surface for a scan to be placed by them.</summary>
    public static async Task AddPlaceableHoldsAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        for (var i = 0; i < 12; i++)
        {
            db.Holds.Add(new Hold
            {
                WallId = h.WallId, X = 0.1 + (i * 0.05), Y = 0.5, Radius = 0.01, FacetId = "0", PlaneAMm = 100 + (i * 200), PlaneBMm = 1200,
            });
        }

        await db.SaveChangesAsync();
    }

    public WallGeometryCorrectionService Service(WallTestHarness h) => GeometryCorrectionFixture.Service(h, Queue);

    public Task<string> AddAsync(WallTestHarness h) => Service(h).AddAsync(h.WallId, "u0", ModelId);

    public static async Task<WallGeometryModel> ActiveAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.WallGeometryModels.AsNoTracking().SingleAsync(m => m.WallId == h.WallId && m.IsActive);
    }
}
