// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The offline revise request's hold types, as the JSON the queue replays: the set a current client sends, and the single
/// <c>holdType</c> a request queued by a 0.7.0 client still carries, which speaks for the grips only.
/// </summary>
public sealed class OfflineReviseHoldTypesTests
{
    private const BoulderHoldType Stored = BoulderHoldType.Crimp | BoulderHoldType.HeelHook;

    [Theory]
    [InlineData("""{"name":"B","holdTypes":["Pinch","Toe hook"]}""", BoulderHoldType.Pinch | BoulderHoldType.ToeHook)]
    [InlineData("""{"name":"B","holdTypes":[]}""", BoulderHoldType.None)]
    [InlineData("""{"name":"B","holdType":"Sloper"}""", BoulderHoldType.Sloper | BoulderHoldType.HeelHook)]
    [InlineData("""{"name":"B","holdType":""}""", BoulderHoldType.HeelHook)]
    [InlineData("""{"name":"B"}""", Stored)]
    [InlineData("""{"name":"B","holdType":"Bogus"}""", Stored)]
    [InlineData("""{"name":"B","holdType":"Crimp"}""", Stored)]
    public async Task TheRequestsHoldTypes_ReachTheRevision(string json, BoulderHoldType expected)
    {
        var request = JsonSerializer.Deserialize<ReviseBoulderRequest>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        BoulderHoldTypeChange? sent = null;
        var boulders = Substitute.For<IBoulderService>();
        boulders.ReviseBoulderAsync(default, default, default, default, default, default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(call =>
            {
                sent = call.ArgAt<BoulderHoldTypeChange?>(11);
                return new Boulder { Name = "B" };
            });
        var currentUser = Substitute.For<ICurrentUserService>();

        await new OfflineBouldersController(boulders, currentUser, Substitute.For<IWallHoldTypeService>()).Revise(Guid.NewGuid(), request);

        Assert.Equal(expected, sent is { } change ? change.ApplyTo(Stored) : Stored);
    }

    [Theory]
    [InlineData("Crimp", BoulderHoldType.Crimp | BoulderHoldType.Pinch)]
    [InlineData("Jug", BoulderHoldType.Jug)]
    public void AStale070Replay_KeepsSeveralGrips_UnlessItNamesAnotherOne(string legacy, BoulderHoldType expected)
    {
        var request = JsonSerializer.Deserialize<ReviseBoulderRequest>(
            $$"""{"name":"B","holdType":"{{legacy}}"}""", new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var change = BoulderHoldTypeChange.FromRequest(request.HoldTypes, request.HoldType)!.Value;
        Assert.Equal(expected, change.ApplyTo(BoulderHoldType.Crimp | BoulderHoldType.Pinch));
    }

    [Fact]
    public async Task AWallsOwnType_SurvivesAFormWithoutIt_AndAFormThatKnowsItCanSwitchItOff()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var mono = (await h.WallHoldTypes.AddAsync(h.WallId, "Mono")).Flag;
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "B", null, [new BoulderHoldInput(holds[0].Id)]);
        var controller = new OfflineBouldersController(h.BoulderService, h.CurrentUser, h.WallHoldTypes);

        await controller.Revise(boulder.Id, Queued(["Mono", "Crimp"], known: null));
        Assert.Equal(mono | BoulderHoldType.Crimp, await StoredAsync(h, boulder.Id));

        await controller.Revise(boulder.Id, Queued(["Jug"], known: null));
        Assert.Equal(mono | BoulderHoldType.Jug, await StoredAsync(h, boulder.Id));

        await controller.Revise(boulder.Id, Queued(["Jug"], known: (int)(mono | BoulderHoldTypes.AppBaseline)));
        Assert.Equal(BoulderHoldType.Jug, await StoredAsync(h, boulder.Id));
    }

    [Fact]
    public async Task AFormQueuedBeforeARename_KeepsTheRenamedType()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var mono = (await h.WallHoldTypes.AddAsync(h.WallId, "Mono")).Flag;
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "B", null, [new BoulderHoldInput(holds[0].Id)]);
        await h.BoulderService.SetBoulderHoldTypesAsync(boulder.Id, mono);
        await h.WallHoldTypes.RenameAsync(h.WallId, mono, "Monos");
        var controller = new OfflineBouldersController(h.BoulderService, h.CurrentUser, h.WallHoldTypes);

        await controller.Revise(boulder.Id, Queued(["Mono", "Jug"], known: (int)(mono | BoulderHoldTypes.AppBaseline)));

        Assert.Equal(mono | BoulderHoldType.Jug, await StoredAsync(h, boulder.Id));
    }

    private static ReviseBoulderRequest Queued(List<string?> names, int? known) => new()
    {
        Name = "B",
        HoldTypes = names,
        KnownHoldTypes = known,
        Holds = null,
    };

    private static async Task<BoulderHoldType> StoredAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return (await db.Boulders.SingleAsync(b => b.Id == id)).HoldTypes;
    }
}
