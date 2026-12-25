// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using static Blocwerk.Core.Tests.DevicePanelHoldsControllerTests;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The device hold editor's holes, pull, squeeze and product. Bodies are read from and written to JSON with the options the
/// app's controllers use, because "sent or not" only exists there.
/// </summary>
public sealed class DevicePanelHoldBatchFieldsTests
{
    private const string NoProduct = "That hold product no longer exists. Reload the page.";
    private static readonly JsonSerializerOptions Api = new JsonOptions().JsonSerializerOptions;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUpdateWithoutPullSqueezeAndProduct_LeavesThem(bool keepAbsent)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var product = await SeedAsync(f);

        await SaveAsync(f, Updated(f, keepAbsent, "\"color\": \"red\""), 200);

        var hold = await f.LoadHoldAsync(f.Centre.Id);
        Assert.Equal("red", hold.Color);
        Assert.Equal((0.1, 0.2, 0.3, 0.4, (Guid?)product), (hold.PullDx, hold.PullDy, hold.SqueezeDx, hold.SqueezeDy, hold.HoldProductId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnExplicitNull_ClearsEach(bool keepAbsent)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await SeedAsync(f);

        await SaveAsync(f, Updated(f, keepAbsent, "\"pull\": null, \"squeeze\": null, \"productId\": null"), 200);

        var hold = await f.LoadHoldAsync(f.Centre.Id);
        Assert.Null(hold.GetPull());
        Assert.Null(hold.GetSqueeze());
        Assert.Null(hold.HoldProductId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SentValues_AreWritten(bool keepAbsent)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var product = await SeedAsync(f);
        var fields = $$"""
            "pull": { "dx": -0.1, "dy": 0.05 }, "squeeze": { "dx": 0.2, "dy": 0 }, "productId": "{{product}}"
            """;

        await SaveAsync(f, Updated(f, keepAbsent, fields), 200);

        var hold = await f.LoadHoldAsync(f.Centre.Id);
        Assert.Equal((-0.1, 0.05, 0.2, 0.0, (Guid?)product), (hold.PullDx, hold.PullDy, hold.SqueezeDx, hold.SqueezeDy, hold.HoldProductId));
    }

    [Fact]
    public async Task AnAddedHold_GetsPullSqueezeAndProduct()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var product = await SeedAsync(f);
        var clientId = Guid.NewGuid();
        var json = Added(clientId, $$"""
            "pull": { "dx": 0, "dy": 0.1 }, "squeeze": { "dx": 0.1, "dy": 0 }, "productId": "{{product}}"
            """);

        var done = Value<DevicePanelHoldBatchResponse>(await SaveAsync(f, json, 200), 200);

        var hold = await f.LoadHoldAsync(done.SavedIds[clientId]);
        Assert.Equal((0.0, 0.1, 0.1, 0.0, (Guid?)product), (hold.PullDx, hold.PullDy, hold.SqueezeDx, hold.SqueezeDy, hold.HoldProductId));
    }

    [Theory]
    [InlineData("pull", DevicePanelHoldAdd.PullWithoutDirection)]
    [InlineData("squeeze", DevicePanelHoldAdd.SqueezeWithoutDirection)]
    public async Task AnAddedHoldWithoutADirection_IsLeftOut_AndTheRestSaved(string field, string message)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var clientId = Guid.NewGuid();
        var json = $$"""
            { "added": [{ "clientId": "{{clientId}}", "x": 0.2, "y": 0.2, "radius": 0.02, "{{field}}": { "dx": 0, "dy": 0 } }],
              "updated": [{ "id": "{{f.Centre.Id}}", "keepAbsent": true, "color": "red" }] }
            """;

        var failed = Value<DevicePanelHoldBatchFailed>(await SaveAsync(f, json, 400), 400);

        Assert.Equal(message, failed.Saved.Refused[clientId]);
        Assert.Empty(failed.Saved.SavedIds);
        Assert.Equal("red", (await f.LoadHoldAsync(f.Centre.Id)).Color);
    }

    [Theory]
    [InlineData("\"pull\": { \"dx\": 0, \"dy\": 0 }", DevicePanelHoldAdd.PullWithoutDirection)]
    [InlineData("\"squeeze\": { \"dx\": 3, \"dy\": 0 }", DevicePanelHoldAdd.SqueezeWithoutDirection)]
    public async Task AnUpdateWithoutADirection_IsLeftOut_AndTheRestSaved(string field, string message)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var json = $$"""
            { "updated": [{ "id": "{{f.Centre.Id}}", "keepAbsent": true, "color": "red", {{field}} },
                          { "id": "{{f.Edge.Id}}", "keepAbsent": true, "color": "blue" }] }
            """;

        var failed = Value<DevicePanelHoldBatchFailed>(await SaveAsync(f, json, 400), 400);

        Assert.Equal(message, failed.Saved.Refused[f.Centre.Id]);
        Assert.Equal([f.Edge.Id], failed.Saved.Updated);
        Assert.Equal("blue", (await f.LoadHoldAsync(f.Edge.Id)).Color);
        Assert.NotEqual("red", (await f.LoadHoldAsync(f.Centre.Id)).Color);
    }

    [Theory]
    [InlineData("\"productId\": \"0b6c3f0e-0000-4000-8000-000000000001\"", NoProduct)]
    public async Task ARefusedUpdate_Is400_AndTheBatchStopsThere(string field, string message)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var json = $$"""
            { "updated": [{ "id": "{{f.Centre.Id}}", "keepAbsent": true, {{field}} },
                          { "id": "{{f.Edge.Id}}", "keepAbsent": true, "color": "blue" }] }
            """;

        var failed = Value<DevicePanelHoldBatchFailed>(await SaveAsync(f, json, 400), 400);

        Assert.Equal(message, failed.Message);
        Assert.Empty(failed.Saved.Updated);
        Assert.Null((await f.LoadHoldAsync(f.Edge.Id)).Color);
    }

    [Fact]
    public async Task AnAddedHoldOfNoProduct_Is400()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var json = Added(Guid.NewGuid(), $"\"productId\": \"{Guid.NewGuid()}\"");

        var failed = Value<DevicePanelHoldBatchFailed>(await SaveAsync(f, json, 400), 400);

        Assert.Equal(NoProduct, failed.Message);
        Assert.Empty(failed.Saved.SavedIds);
    }

    [Fact]
    public async Task ShapeHoles_IsAlwaysInTheJson_NullOrTheRings()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await using (var db = f.Harness.CreateContext())
        {
            var centre = await db.Holds.FindAsync(f.Centre.Id);
            centre!.ShapeHoles = [[new() { Dx = 0.001, Dy = 0 }, new() { Dx = 0, Dy = 0.001 }, new() { Dx = -0.001, Dy = 0 }]];
            await db.SaveChangesAsync();
        }

        var read = Ok(await Controller(f).List(f.Harness.WallId, f.PanelId, default));
        var json = JsonSerializer.SerializeToElement(read, Api).EnumerateArray().ToDictionary(h => h.GetProperty("id").GetGuid());

        Assert.Equal(JsonValueKind.Null, json[f.Edge.Id].GetProperty("shapeHoles").ValueKind);
        var ring = Assert.Single(json[f.Centre.Id].GetProperty("shapeHoles").EnumerateArray());
        Assert.Equal(3, ring.GetArrayLength());
        Assert.Equal(0.001, ring[0].GetProperty("dx").GetDouble());
        Assert.Equal(0, ring[0].GetProperty("dy").GetDouble());
    }

    private static string Updated(PanelCropFixture f, bool keepAbsent, string fields) =>
        $$"""
        { "updated": [{ "id": "{{f.Centre.Id}}", "keepAbsent": {{(keepAbsent ? "true" : "false")}},
          "x": 0.5, "y": 0.5, "radius": 0.03, "category": "Hand", {{fields}} }] }
        """;

    private static string Added(Guid clientId, string fields) =>
        $$"""{ "added": [{ "clientId": "{{clientId}}", "x": 0.2, "y": 0.2, "radius": 0.02, {{fields}} }] }""";

    private static async Task<IActionResult> SaveAsync(PanelCropFixture f, string json, int status)
    {
        var body = JsonSerializer.Deserialize<DevicePanelHoldBatchRequest>(json, Api)!;
        var answer = await Controller(f).Save(f.Harness.WallId, f.PanelId, body, default);
        Assert.Equal(status, Assert.IsAssignableFrom<ObjectResult>(answer).StatusCode ?? 200);
        return answer;
    }

    /// <summary>A product, set on the centre hold together with a pull and a squeeze.</summary>
    private static async Task<Guid> SeedAsync(PanelCropFixture f)
    {
        await using var db = f.Harness.CreateContext();
        var maker = new HoldManufacturer { Name = "Maker" };
        var product = new HoldProduct { ManufacturerId = maker.Id, Name = "Jug" };
        db.Add(maker);
        db.Add(product);
        var centre = await db.Holds.FindAsync(f.Centre.Id);
        (centre!.PullDx, centre.PullDy, centre.SqueezeDx, centre.SqueezeDy, centre.HoldProductId) = (0.1, 0.2, 0.3, 0.4, product.Id);
        await db.SaveChangesAsync();
        return product.Id;
    }
}
