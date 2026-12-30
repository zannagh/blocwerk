// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using static Blocwerk.Core.Tests.DevicePanelHoldsControllerTests;

namespace Blocwerk.Core.Tests.PullProposals;

/// <summary>The app keeps or removes a suggested pull direction, also when somebody else was faster.</summary>
public sealed class KeptSuggestionApiTests
{
    private const string Keep = "\"pull\": { \"dx\": 0, \"dy\": 0.05 }, \"pullWasSuggested\": true";
    private const string Drop = "\"dropProposedPull\": true";
    private static readonly JsonSerializerOptions Api = new JsonOptions().JsonSerializerOptions;

    [Theory]
    [InlineData(Keep, "", false, 0.05)]
    [InlineData(Keep, "", true, 0.05)]
    [InlineData(Keep, "set", false, -0.07)]
    [InlineData(Keep, "set", true, null)]
    [InlineData(Keep, "removed", false, null)]
    [InlineData(Keep, "removed", true, null)]
    [InlineData(Drop, "", false, null)]
    [InlineData(Drop, "set", false, -0.07)]
    public async Task ASuggestionIsKeptOrRemoved_ButNeverOverWhatSomebodyDidMeanwhile(string fields, string meanwhile, bool mark, double? pull)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await ChangeAsync(f, h => Assert.True(h.ProposePull(new ShapePoint { Dx = 0, Dy = 0.05 }, 7)));
        var revision = (await f.LoadHoldAsync(f.Edge.Id)).Revision;
        if (meanwhile == "set")
        {
            await ChangeAsync(f, h => h.SetPull(new ShapePoint { Dx = 0, Dy = -0.07 }));
        }
        else if (meanwhile == "removed")
        {
            await ChangeAsync(f, h => h.DropProposedPull());
            Assert.Equal(revision, (await f.LoadHoldAsync(f.Edge.Id)).Revision);
        }

        // Twice: a resend changes nothing.
        for (var send = 0; send < 2; send++)
        {
            Assert.Equal(200, await SaveAsync(f, fields, mark));
            var hold = await f.LoadHoldAsync(f.Edge.Id);
            Assert.Equal((pull, null), (hold.PullDy, hold.ProposedPullDy));
        }
    }

    [Fact]
    public async Task ClearingThePull_LeavesTheSuggestion()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await ChangeAsync(f, h => Assert.True(h.ProposePull(new ShapePoint { Dx = 0, Dy = 0.05 }, 7)));

        Assert.Equal(200, await SaveAsync(f, "\"pull\": null", mark: false));

        Assert.Equal(0.05, (await f.LoadHoldAsync(f.Edge.Id)).ProposedPullDy);
    }

    [Theory]
    [InlineData(Keep)]
    [InlineData(Drop)]
    public async Task WhoMayNotEditTheHolds_ChangesNothing(string fields)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await ChangeAsync(f, h => Assert.True(h.ProposePull(new ShapePoint { Dx = 0, Dy = 0.05 }, 7)));
        f.Harness.ActingUser = await f.Harness.AddMemberAsync("member@test", WallRole.Member);

        Assert.Equal(403, await SaveAsync(f, fields, mark: false));

        var hold = await f.LoadHoldAsync(f.Edge.Id);
        Assert.Equal((null, 0.05), (hold.PullDy, hold.ProposedPullDy));
    }

    private static async Task ChangeAsync(PanelCropFixture f, Action<Hold> change)
    {
        await using var db = f.Harness.CreateContext();
        change((await db.Holds.FindAsync(f.Edge.Id))!);
        await db.SaveChangesAsync();
    }

    private static async Task<int> SaveAsync(PanelCropFixture f, string fields, bool mark)
    {
        var marked = mark ? $", \"markedChanged\": [\"{f.Edge.Id}\"]" : string.Empty;
        var json = $"{{ \"updated\": [{{ \"id\": \"{f.Edge.Id}\", \"keepAbsent\": true, {fields} }}]{marked} }}";
        var body = JsonSerializer.Deserialize<DevicePanelHoldBatchRequest>(json, Api)!;
        return Assert.IsAssignableFrom<ObjectResult>(await Controller(f).Save(f.Harness.WallId, f.PanelId, body, default)).StatusCode ?? 200;
    }
}
