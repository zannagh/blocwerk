// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>GET /api/v1/walls/{w}/boulders/{b}/then</c>: a boulder's holds at an earlier generation, for the wall's members
/// (guests included); everything else is a bare 404.
/// </summary>
public sealed class DeviceBoulderThenTests
{
    [Fact]
    public async Task AMemberAndAGuest_GetTheHoldsOfTheGenerationTheThenViewShows()
    {
        using var h = new WallTestHarness();
        var (older, boulderId) = await CarriedBoulderAsync(h);

        var then = Then(await GetAsync(h, h.WallId, boulderId));
        Assert.Equal(GenerationReadScenario.Current - 1, then.Generation);
        Assert.Equal(older.Order(), then.Holds.Select(x => x.Id));
        Assert.All(then.Holds, x => Assert.Equal(GenerationReadScenario.Current - 1, x.Generation));
        Assert.Equal(then.Holds.Select(x => x.Id), then.BoulderHolds.Select(x => x.HoldId));
        Assert.Equal("Start", then.BoulderHolds.Single(x => x.HoldId == older[0]).Type);
        Assert.All(then.BoulderHolds, x => Assert.Equal("HandAndFoot", x.Usage));
        Assert.Equal(0, then.MissingHolds);

        h.ActingUser = await h.AddMemberAsync("guest@test", WallRole.Guest);
        Assert.Equal(older.Order(), Then(await GetAsync(h, h.WallId, boulderId)).Holds.Select(x => x.Id));
    }

    [Fact]
    public async Task AHoldWithNoRowAtTheNamedGeneration_IsCountedAsMissing()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0, generation: GenerationReadScenario.Current);
        var newer = await GenerationReadScenario.AddHoldsAsync(h, GenerationReadScenario.Current, 3);
        var older = await GenerationReadScenario.AddHoldsAsync(h, GenerationReadScenario.Current - 1, 2);
        await GenerationReadScenario.LinkAsync(h, older, newer);
        var boulderId = await GenerationReadScenario.AddBoulderAsync(h, h.WallId, newer);

        var then = Then(await GetAsync(h, h.WallId, boulderId, GenerationReadScenario.Current - 1));
        Assert.Equal(GenerationReadScenario.Current - 1, then.Generation);
        Assert.Equal(older.Order(), then.Holds.Select(x => x.Id));
        Assert.Equal(1, then.MissingHolds);
    }

    [Fact]
    public async Task ABoulderWithNoOlderState_AnswersNoGenerationAndNoHolds()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0, generation: GenerationReadScenario.Current);
        var live = await GenerationReadScenario.AddHoldsAsync(h, GenerationReadScenario.Current, 2);
        var boulderId = await GenerationReadScenario.AddBoulderAsync(h, h.WallId, live);

        var then = Then(await GetAsync(h, h.WallId, boulderId));
        Assert.Null(then.Generation);
        Assert.Empty(then.Holds);
        Assert.Empty(then.BoulderHolds);
        Assert.Equal(0, then.MissingHolds);
    }

    [Fact]
    public async Task AGenerationNoneOfTheHoldsMapsTo_AnswersNoGeneration_AsABoulderWithNoOlderState()
    {
        using var h = new WallTestHarness();
        var (_, boulderId) = await CarriedBoulderAsync(h);

        // The holds were carried from generation 2 only: nothing of the boulder has a row at generation 1.
        var then = Then(await GetAsync(h, h.WallId, boulderId, 1));
        Assert.Null(then.Generation);
        Assert.Empty(then.Holds);
        Assert.Empty(then.BoulderHolds);
        Assert.Equal(0, then.MissingHolds);
    }

    [Fact]
    public async Task AnArchivedBoulder_StillShowsItsOlderState()
    {
        using var h = new WallTestHarness();
        var (older, boulderId) = await CarriedBoulderAsync(h, archived: true);

        Assert.Equal(older.Order(), Then(await GetAsync(h, h.WallId, boulderId)).Holds.Select(x => x.Id));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(GenerationReadScenario.Current + 1)]
    public async Task AGenerationTheWallNeverHad_Is404(int generation)
    {
        using var h = new WallTestHarness();
        var (_, boulderId) = await CarriedBoulderAsync(h);

        Assert.IsType<NotFoundResult>(await GetAsync(h, h.WallId, boulderId, generation));
    }

    [Fact]
    public async Task ABoulderOfAnotherWall_AnUnknownBoulder_AndAnOutsider_Are404()
    {
        using var h = new WallTestHarness();
        var (_, boulderId) = await CarriedBoulderAsync(h);
        var otherWallId = await AddOtherWallAsync(h);
        var otherBoulderId = await GenerationReadScenario.AddBoulderAsync(h, otherWallId, []);

        Assert.IsType<NotFoundResult>(await GetAsync(h, h.WallId, otherBoulderId));
        Assert.IsType<NotFoundResult>(await GetAsync(h, otherWallId, boulderId));
        Assert.IsType<NotFoundResult>(await GetAsync(h, h.WallId, Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await GetAsync(h, Guid.NewGuid(), boulderId));

        await GenerationReadScenario.ActAsOutsiderAsync(h);
        Assert.IsType<NotFoundResult>(await GetAsync(h, h.WallId, boulderId));
        Assert.IsType<NotFoundResult>(await GetAsync(h, h.WallId, boulderId, GenerationReadScenario.Current - 1));
    }

    private static Task<IActionResult> GetAsync(WallTestHarness h, Guid wallId, Guid boulderId, int? generation = null) =>
        GenerationReadScenario.Controller(h).GetBoulderThen(wallId, boulderId, generation, default);

    private static DeviceBoulderThen Then(IActionResult result) =>
        Assert.IsType<DeviceBoulderThen>(Assert.IsType<OkObjectResult>(result).Value);

    /// <summary>A boulder on three holds of today's generation, each carried from a hold of the generation before.</summary>
    private static async Task<(List<Guid> Older, Guid BoulderId)> CarriedBoulderAsync(WallTestHarness h, bool archived = false)
    {
        await h.SeedWallAsync(holdCount: 0, generation: GenerationReadScenario.Current);
        var newer = await GenerationReadScenario.AddHoldsAsync(h, GenerationReadScenario.Current, 3);
        var older = await GenerationReadScenario.AddHoldsAsync(h, GenerationReadScenario.Current - 1, 3);
        await GenerationReadScenario.LinkAsync(h, older, newer);
        return (older, await GenerationReadScenario.AddBoulderAsync(h, h.WallId, newer, archived));
    }

    /// <summary>A second wall the owner is an admin of.</summary>
    private static async Task<Guid> AddOtherWallAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var wall = new Wall { Name = "Other", OwnerId = h.Owner.Id, CurrentGeneration = GenerationReadScenario.Current };
        db.Walls.Add(wall);
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = h.Owner.Id, Role = WallRole.Admin });
        await db.SaveChangesAsync();
        return wall.Id;
    }
}
