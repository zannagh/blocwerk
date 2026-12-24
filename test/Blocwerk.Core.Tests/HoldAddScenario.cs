// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Controllers;

namespace Blocwerk.Core.Tests;

/// <summary>A new hold with a smooth outline, a name and the kickboard mark, sent by the app and compared with an update of the same.</summary>
internal static class HoldAddScenario
{
    /// <summary>The corners of the outline: far from their curve, so a hold that lost its control points shows.</summary>
    public const string Corners = """[{"dx":-0.04,"dy":-0.03},{"dx":0.05,"dy":-0.02},{"dx":0.03,"dy":0.04},{"dx":-0.03,"dy":0.03}]""";

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public static List<ShapePoint> Points => JsonSerializer.Deserialize<List<ShapePoint>>(Corners, Web)!;

    /// <summary>Sends a batch as the app does (JSON) and answers it with the added hold as stored.</summary>
    public static async Task<(DevicePanelHoldBatchResponse Answer, DevicePanelHold Added)> AddAsync(PanelCropFixture f, string fields)
    {
        var clientId = Guid.NewGuid();
        var json = $$"""{"added":[{"clientId":"{{clientId}}","x":0.3,"y":0.4,"radius":0.03{{fields}}}]}""";
        var body = JsonSerializer.Deserialize<DevicePanelHoldBatchRequest>(json, Web);
        var saved = await DevicePanelHoldsControllerTests.Controller(f).Save(f.Harness.WallId, f.PanelId, body, default);
        var answer = DevicePanelHoldsControllerTests.Value<DevicePanelHoldBatchResponse>(saved, 200);
        return (answer, answer.Holds.Single(h => h.Id == answer.SavedIds[clientId]));
    }

    /// <summary>An added hold is stored, and answered, exactly as an update with the same outline, name and mark stores one.</summary>
    public static async Task AnAddedHoldIsStoredAsAnUpdateStoresItAsync(PanelCropFixture f)
    {
        await f.SeedAsync();

        var (_, added) = await AddAsync(f, $""","shapePoints":{Corners},"shapeControlPoints":{Corners},"name":"Big jug","isOnKickboard":true""");

        var update = new DevicePanelHoldUpdate
        {
            Id = f.Centre.Id, X = 0.5, Y = 0.5, Radius = 0.03, ShapePoints = Points, ShapeControlPoints = Points, Name = "Big jug", IsOnKickboard = true,
        };
        var second = await DevicePanelHoldsControllerTests.Controller(f).Save(
            f.Harness.WallId, f.PanelId, new DevicePanelHoldBatchRequest { Updated = [update] }, default);
        var updated = DevicePanelHoldsControllerTests.Value<DevicePanelHoldBatchResponse>(second, 200).Holds.Single(h => h.Id == f.Centre.Id);

        Assert.Equal(("Big jug", true), (added.Name, added.IsOnKickboard));
        Assert.Equal((updated.Name, updated.IsOnKickboard), (added.Name, added.IsOnKickboard));
        Assert.Equal(Offsets(Points), Offsets(added.ShapeControlPoints));
        Assert.Equal(Offsets(updated.ShapeControlPoints), Offsets(added.ShapeControlPoints));
        Assert.Equal(Offsets(updated.ShapePoints), Offsets(added.ShapePoints));
        Assert.Equal(Offsets(HoldOutlineSpline.Densify(Points)), Offsets(added.ShapePoints));

        await using var db = f.Harness.CreateContext();
        var stored = (await db.Holds.FindAsync(added.Id))!;
        Assert.True(HoldOutlineSpline.IsSmooth(stored));
        Assert.Equal(("Big jug", true), (stored.Name, stored.IsOnKickboard));
    }

    public static List<(double Dx, double Dy)>? Offsets(List<ShapePoint>? points) => points?.Select(p => (p.Dx, p.Dy)).ToList();
}
