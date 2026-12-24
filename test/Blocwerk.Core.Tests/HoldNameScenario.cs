// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;

namespace Blocwerk.Core.Tests;

/// <summary>A batch in which one added and one updated hold have a name the database does not take.</summary>
internal static class HoldNameScenario
{
    public static readonly string Longest = new('a', 64);

    public static readonly string TooLong = new('a', 65);

    /// <summary>Only the two are left out, with the reason; a resend with shorter names saves them, and nothing twice.</summary>
    public static async Task OnlyTheHoldsWithTooLongANameAreLeftOutAsync(PanelCropFixture f)
    {
        await f.SeedAsync();
        var (bad, good) = (Guid.NewGuid(), Guid.NewGuid());

        var refused = DevicePanelHoldsControllerTests.Value<DevicePanelHoldBatchFailed>(await SaveAsync(f, Batch(f, bad, good, TooLong)), 400);

        Assert.Equal($"{HoldNameTooLongException.Refusal} {DevicePanelHoldsController.RestSaved}", refused.Message);
        Assert.Equal(new[] { bad, f.Centre.Id }.Order(), refused.Saved.Refused.Keys.Order());
        Assert.All(refused.Saved.Refused.Values, reason => Assert.Equal(HoldNameTooLongException.Refusal, reason));
        Assert.Equal([good], refused.Saved.SavedIds.Keys);
        Assert.Empty(refused.Saved.Updated);
        Assert.Equal([f.Edge.Id], refused.Saved.Deleted);
        await using (var db = f.Harness.CreateContext())
        {
            Assert.Equal(Longest, (await db.Holds.FindAsync(refused.Saved.SavedIds[good]))!.Name);
            var centre = (await db.Holds.FindAsync(f.Centre.Id))!;
            Assert.Equal((f.Centre.X, f.Centre.Name), (centre.X, centre.Name));
        }

        var saved = DevicePanelHoldsControllerTests.Value<DevicePanelHoldBatchResponse>(await SaveAsync(f, Batch(f, bad, good, Longest)), 200);

        Assert.Equal(refused.Saved.SavedIds[good], saved.SavedIds[good]);
        Assert.Equal(new[] { f.Centre.Id, saved.SavedIds[bad], saved.SavedIds[good] }.Order(), saved.Holds.Select(h => h.Id).Order());
        Assert.All(saved.Holds, h => Assert.Equal(Longest, h.Name));
    }

    public static Task<Microsoft.AspNetCore.Mvc.IActionResult> SaveAsync(PanelCropFixture f, DevicePanelHoldBatchRequest batch) =>
        DevicePanelHoldsControllerTests.Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default);

    private static DevicePanelHoldBatchRequest Batch(PanelCropFixture f, Guid bad, Guid good, string name) => new()
    {
        Added =
        [
            new DevicePanelHoldAdd { ClientId = bad, X = 0.2, Y = 0.2, Radius = 0.02, Name = name },
            new DevicePanelHoldAdd { ClientId = good, X = 0.3, Y = 0.7, Radius = 0.02, Name = Longest },
        ],
        Updated = [new DevicePanelHoldUpdate { Id = f.Centre.Id, X = 0.55, Y = 0.5, Radius = 0.03, Name = name }],
        Deleted = [f.Edge.Id],
    };
}
