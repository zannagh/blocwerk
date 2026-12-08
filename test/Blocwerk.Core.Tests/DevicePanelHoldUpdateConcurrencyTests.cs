// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static Blocwerk.Core.Tests.DevicePanelHoldsControllerTests;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The device hold batch's updates against concurrent edits: <c>keepAbsent</c> writes only the fields sent (left out
/// keeps, null clears), <c>expectedRevision</c> refuses to overwrite a hold changed since (409 with its current state,
/// the rest saved, also when two saves race), a resend of an update that landed is done, a save without a revision that
/// loses a race is tried again on top, and older builds (neither field) behave as before.
/// Bodies are read from JSON, as the app sends them, because "left out" only exists there.
/// </summary>
public sealed class DevicePanelHoldUpdateConcurrencyTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task KeepAbsent_KeepsWhatIsLeftOut_AndClearsAnExplicitNull()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await WebEditAsync(f, "green", "Crimp");

        var body = Batch($$"""{ "id": "{{f.Centre.Id}}", "keepAbsent": true, "color": null, "category": "Foot" }""");
        Value<DevicePanelHoldBatchResponse>(await Controller(f).Save(f.Harness.WallId, f.PanelId, body, default), 200);

        var hold = await f.LoadHoldAsync(f.Centre.Id);
        Assert.Null(hold.Color);
        Assert.Equal(HoldCategory.Foot, hold.Category);
        Assert.Equal(("Crimp", HoldMaterial.PE, true), (hold.Name, hold.Material, hold.IsOnKickboard));
        Assert.Equal((0.5, 0.5), (hold.X, hold.Y));
        Assert.NotNull(hold.ShapePoints);
    }

    [Fact]
    public async Task AnOlderBuild_WithoutKeepAbsentOrRevision_WritesTheWholeStateAsBefore()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await WebEditAsync(f, "green", "Crimp");

        var body = Batch($$"""{ "id": "{{f.Centre.Id}}", "x": 0.6, "y": 0.5, "radius": 0.03, "category": "Hand" }""");
        Value<DevicePanelHoldBatchResponse>(await Controller(f).Save(f.Harness.WallId, f.PanelId, body, default), 200);

        var hold = await f.LoadHoldAsync(f.Centre.Id);
        Assert.Equal((0.6, (string?)null, (HoldMaterial?)null, false), (hold.X, hold.Color, hold.Material, hold.IsOnKickboard));
        Assert.Equal("Crimp", hold.Name); // the name is kept when left out, as it always was
    }

    [Fact]
    public async Task AStaleRevision_LeavesThatHold_SavesTheRest_AndAnswers409WithItsCurrentState()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var read = Ok(await Controller(f).List(f.Harness.WallId, f.PanelId, default));
        var (centre, edge) = (read.Single(h => h.Id == f.Centre.Id), read.Single(h => h.Id == f.Edge.Id));
        await WebEditAsync(f, "green", "Crimp");

        var clientId = Guid.NewGuid();
        var body = Batch(
            $$"""
            { "id": "{{f.Centre.Id}}", "keepAbsent": true, "expectedRevision": {{centre.Revision}}, "color": "red" },
            { "id": "{{f.Edge.Id}}", "keepAbsent": true, "expectedRevision": {{edge.Revision}}, "color": "blue" }
            """,
            $$"""[{ "clientId": "{{clientId}}", "x": 0.2, "y": 0.2, "radius": 0.02 }]""");
        var stale = Value<DevicePanelHoldBatchFailed>(await Controller(f).Save(f.Harness.WallId, f.PanelId, body, default), 409);

        Assert.Equal(DevicePanelHoldsController.StaleHolds, stale.Message);
        Assert.Equal([f.Centre.Id], stale.Saved.Stale);
        Assert.Equal([f.Edge.Id], stale.Saved.Updated);
        Assert.Contains(clientId, stale.Saved.SavedIds.Keys);
        var current = Assert.Single(stale.Current!);
        Assert.Equal((f.Centre.Id, "green", centre.Revision + 1), (current.Id, current.Color, current.Revision));
        Assert.Equal("green", (await f.LoadHoldAsync(f.Centre.Id)).Color);
        Assert.Equal("blue", (await f.LoadHoldAsync(f.Edge.Id)).Color);
    }

    [Fact]
    public async Task TheSameBatchSentTwice_WithItsRevision_IsDoneTheSecondTime()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var revision = Ok(await Controller(f).List(f.Harness.WallId, f.PanelId, default)).Single(h => h.Id == f.Centre.Id).Revision;
        var clientId = Guid.NewGuid();
        var json = $$"""{ "id": "{{f.Centre.Id}}", "keepAbsent": true, "expectedRevision": {{revision}}, "color": "red", "name": "Jug" }""";
        var added = $$"""[{ "clientId": "{{clientId}}", "x": 0.2, "y": 0.2, "radius": 0.02 }]""";

        var first = Value<DevicePanelHoldBatchResponse>(await Controller(f).Save(f.Harness.WallId, f.PanelId, Batch(json, added), default), 200);
        var again = Value<DevicePanelHoldBatchResponse>(await Controller(f).Save(f.Harness.WallId, f.PanelId, Batch(json, added), default), 200);

        Assert.Equal(first.SavedIds[clientId], again.SavedIds[clientId]);
        var centre = again.Holds.Single(h => h.Id == f.Centre.Id);
        Assert.Equal(("red", "Jug", revision + 1), (centre.Color, centre.Name, centre.Revision));
    }

    [Fact]
    public async Task KeepAbsent_WithOnlyPartOfThePosition_Is400()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();

        var body = Batch($$"""{ "id": "{{f.Centre.Id}}", "keepAbsent": true, "x": 0.7 }""");
        var refused = Assert.IsType<BadRequestObjectResult>(await Controller(f).Save(f.Harness.WallId, f.PanelId, body, default));

        Assert.Equal(DevicePanelHoldBatchRequest.SplitGeometry, Assert.IsType<ApiErrorResponse>(refused.Value).Message);
        Assert.Equal(0.5, (await f.LoadHoldAsync(f.Centre.Id)).X);
    }

    [Fact]
    public async Task TwoSavesOnTheSameRevision_Racing_OneIsSaved_TheOtherIs409()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var revision = Ok(await Controller(f).List(f.Harness.WallId, f.PanelId, default)).Single(h => h.Id == f.Centre.Id).Revision;
        IActionResult? first = null;
        var api = Racing(f, async () =>
            first = await Controller(f).Save(f.Harness.WallId, f.PanelId, Batch(Recolour(f, revision, "red")), default));

        var second = await api.Save(f.Harness.WallId, f.PanelId, Batch(Recolour(f, revision, "blue")), default);

        Value<DevicePanelHoldBatchResponse>(first!, 200);
        var stale = Value<DevicePanelHoldBatchFailed>(second, 409);
        Assert.Equal([f.Centre.Id], stale.Saved.Stale);
        Assert.Equal(("red", revision + 1), (stale.Current!.Single().Color, stale.Current!.Single().Revision));
        Assert.Equal("red", (await f.LoadHoldAsync(f.Centre.Id)).Color);
    }

    [Fact]
    public async Task ASaveWithoutARevision_ThatLosesARace_IsTriedAgainOnTopOfTheOtherEdit()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var api = Racing(f, () => WebEditAsync(f, "green", "Crimp"));

        var body = Batch($$"""{ "id": "{{f.Centre.Id}}", "keepAbsent": true, "color": "blue" }""");
        Value<DevicePanelHoldBatchResponse>(await api.Save(f.Harness.WallId, f.PanelId, body, default), 200);

        var hold = await f.LoadHoldAsync(f.Centre.Id);
        Assert.Equal(("blue", "Crimp", HoldMaterial.PE), (hold.Color, hold.Name, hold.Material)); // the other edit's columns stay
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AHoldDeletedWhileItsSaveIsOnItsWay_IsGone_Not409(bool withRevision)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var revision = Ok(await Controller(f).List(f.Harness.WallId, f.PanelId, default)).Single(h => h.Id == f.Centre.Id).Revision;
        var api = Racing(f, async () =>
        {
            await using var db = f.Harness.CreateContext();
            db.Holds.Remove(await db.Holds.SingleAsync(h => h.Id == f.Centre.Id));
            await db.SaveChangesAsync();
        });

        var body = withRevision ? Recolour(f, revision, "blue") : $$"""{ "id": "{{f.Centre.Id}}", "keepAbsent": true, "color": "blue" }""";
        var gone = Value<DevicePanelHoldBatchFailed>(await api.Save(f.Harness.WallId, f.PanelId, Batch(body), default), 404);

        Assert.Equal(DevicePanelHoldsController.HoldGone, gone.Message);
        Assert.Empty(gone.Saved.Stale);
    }

    /// <summary>The batch API whose hold saves lose a race to <paramref name="race"/>, run while the first one saves.</summary>
    private static DevicePanelHoldsController Racing(PanelCropFixture f, Func<Task> race)
    {
        var h = f.Harness;
        var factory = new HoldRaceContextFactory(h.DbContextFactory, race);
        return Controller(f, walls: _ => new WallService(factory, h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance));
    }

    private static string Recolour(PanelCropFixture f, int revision, string color) =>
        $$"""{ "id": "{{f.Centre.Id}}", "keepAbsent": true, "expectedRevision": {{revision}}, "color": "{{color}}" }""";

    private static DevicePanelHoldBatchRequest Batch(string updated, string added = "[]") =>
        JsonSerializer.Deserialize<DevicePanelHoldBatchRequest>($$"""{ "added": {{added}}, "updated": [{{updated}}] }""", Web)!;

    /// <summary>A web edit of the centre hold, saved as the web saves (counting its revision up).</summary>
    private static async Task WebEditAsync(PanelCropFixture f, string color, string name)
    {
        await using var db = f.Harness.CreateContext();
        var hold = await db.Holds.FindAsync(f.Centre.Id);
        (hold!.Color, hold.Name, hold.Material, hold.IsOnKickboard) = (color, name, HoldMaterial.PE, true);
        await db.SaveChangesAsync();
    }
}
