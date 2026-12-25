// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.DevicePanelHoldsControllerTests;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>markedUnchanged</c> of the device hold batch: the way back from "Mark changed". Bodies are read from JSON with the
/// options the app's controllers use.
/// </summary>
public sealed class DevicePanelHoldBatchUnchangedTests
{
    private static readonly JsonSerializerOptions Api = new JsonOptions().JsonSerializerOptions;

    [Fact]
    public async Task UnchangedAfterASavedChanged_ClearsTheReviewMark_AndRestoresAHistoricBoulder_OnceAndOnAResend()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await SaveAsync(f, Body("markedChanged", f.Edge.Id), 200);
        await MakeHistoricAsync(f);
        Assert.True((await f.LoadHoldAsync(f.Edge.Id)).NeedsReview);

        var first = await SaveAsync(f, Body("markedUnchanged", f.Edge.Id), 200);
        var again = await SaveAsync(f, Body("markedUnchanged", f.Edge.Id), 200);

        Assert.Equal((1, 0), (first.RestoredBoulders, again.RestoredBoulders));
        Assert.False((await f.LoadHoldAsync(f.Edge.Id)).NeedsReview);
        Assert.Equal((false, false), await BoulderAsync(f));
    }

    [Fact]
    public async Task ABoulderThatWasOnlyFlagged_StaysFlagged()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await SaveAsync(f, Body("markedChanged", f.Edge.Id), 200);

        var done = await SaveAsync(f, Body("markedUnchanged", f.Edge.Id), 200);

        Assert.Equal(0, done.RestoredBoulders);
        Assert.Equal((false, true), await BoulderAsync(f));
    }

    [Fact]
    public async Task UnchangedIsAppliedAfterChanged_SoABoulderWithAChangedHoldStaysHistoric()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await using (var db = f.Harness.CreateContext())
        {
            db.BoulderHolds.Add(new BoulderHold { BoulderId = f.BoulderId, HoldId = f.Centre.Id });
            await db.SaveChangesAsync();
        }

        await MakeHistoricAsync(f);
        var body = $$"""{ "markedChanged": ["{{f.Centre.Id}}"], "markedUnchanged": ["{{f.Edge.Id}}"] }""";

        var done = await SaveAsync(f, body, 200);

        Assert.Equal(0, done.RestoredBoulders);
        Assert.True((await BoulderAsync(f)).Historic);
    }

    [Fact]
    public async Task AFailureAfterwards_ReportsWhatWasMarkedUnchanged()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await MakeHistoricAsync(f);
        var api = Controller(f, walls: w => FailingCallProxy<IWallService>.Wrap(w, nameof(IWallService.DeleteHoldRetiringAsync), 1, new UserFacingException("Not now.")));
        var body = Read($$"""{ "markedUnchanged": ["{{f.Edge.Id}}"], "deleted": ["{{f.Centre.Id}}"] }""");

        var failed = Value<DevicePanelHoldBatchFailed>(await api.Save(f.Harness.WallId, f.PanelId, body, default), 400);

        Assert.Equal([f.Edge.Id], failed.Saved.MarkedUnchanged);
        Assert.Equal(1, failed.Saved.RestoredBoulders);
    }

    [Fact]
    public async Task AHoldGoneWhileItIsMarkedUnchanged_Is404()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var api = Controller(f, walls: w => FailingCallProxy<IWallService>.Wrap(
            w, nameof(IWallService.RestoreBouldersForUnchangedHoldAsync), 1, new InvalidOperationException("Hold not found")));

        var gone = Value<DevicePanelHoldBatchFailed>(
            await api.Save(f.Harness.WallId, f.PanelId, Read(Body("markedUnchanged", f.Edge.Id)), default), 404);

        Assert.Equal(DevicePanelHoldsController.HoldGone, gone.Message);
        Assert.Empty(gone.Saved.MarkedUnchanged);
    }

    [Theory]
    [InlineData("twice")]
    [InlineData("both")]
    [InlineData("panel")]
    public async Task ARefusedList_Is400_AndNothingIsWritten(string problem)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await using var db = f.Harness.CreateContext();
        var elsewhere = await db.Holds.Where(h => h.WallPanelId != f.PanelId).Select(h => h.Id).FirstAsync();
        var (body, message) = problem switch
        {
            "twice" => ($$"""{ "markedUnchanged": ["{{f.Edge.Id}}", "{{f.Edge.Id}}"] }""", "Each id may appear once in markedUnchanged."),
            "both" => (
                $$"""{ "markedChanged": ["{{f.Edge.Id}}"], "markedUnchanged": ["{{f.Edge.Id}}"] }""",
                DevicePanelHoldBatchRequest.ChangedAndUnchanged),
            _ => (Body("markedUnchanged", elsewhere), DevicePanelHoldsController.UnknownHold),
        };

        var refused = Assert.IsAssignableFrom<ObjectResult>(await Controller(f).Save(f.Harness.WallId, f.PanelId, Read(body), default));

        Assert.Equal(400, refused.StatusCode);
        Assert.Equal(message, Assert.IsType<ApiErrorResponse>(refused.Value).Message);
        Assert.False((await f.LoadHoldAsync(f.Edge.Id)).NeedsReview);
    }

    private static DevicePanelHoldBatchRequest Read(string json) => JsonSerializer.Deserialize<DevicePanelHoldBatchRequest>(json, Api)!;

    private static string Body(string list, Guid id) => $$"""{ "{{list}}": ["{{id}}"] }""";

    private static async Task<DevicePanelHoldBatchResponse> SaveAsync(PanelCropFixture f, string json, int status) =>
        Value<DevicePanelHoldBatchResponse>(await Controller(f).Save(f.Harness.WallId, f.PanelId, Read(json), default), status);

    private static async Task MakeHistoricAsync(PanelCropFixture f)
    {
        await using var db = f.Harness.CreateContext();
        await db.Boulders.Where(b => b.Id == f.BoulderId).ExecuteUpdateAsync(u => u.SetProperty(b => b.IsHistoric, true));
    }

    private static async Task<(bool Historic, bool NeedsReview)> BoulderAsync(PanelCropFixture f)
    {
        await using var db = f.Harness.CreateContext();
        var boulder = await db.Boulders.AsNoTracking().SingleAsync(b => b.Id == f.BoulderId);
        return (boulder.IsHistoric, boulder.NeedsReview);
    }
}
