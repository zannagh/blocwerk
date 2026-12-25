// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>GET /api/v1/walls/{w}/boulder-meta</c>: creator and setter ids, beta clips, review state and the edit right per
/// boulder, for members only.
/// </summary>
public sealed class DeviceBoulderMetaControllerTests
{
    [Fact]
    public async Task AMember_SeesWhoSetEachBoulder_ItsFlags_AndWhetherTheyMayEditIt()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync();
        var setter = await h.AddMemberAsync("setter@test", WallRole.Member);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var set = await h.BoulderService.CreateBoulderAsync(h.WallId, "Set", "6A", [new BoulderHoldInput(holds[0].Id)], setterUserIds: [setter.Id]);
        var plain = await h.BoulderService.CreateBoulderAsync(h.WallId, "Plain", "6A", [new BoulderHoldInput(holds[1].Id)]);
        await h.BetaVideoService.AddVideoAsync(set.Id, [0, 0, 0, 0x18], "video/mp4", null, "beta.mp4");
        await using (var db = h.CreateContext())
        {
            await db.Boulders.Where(b => b.Id == plain.Id).ExecuteUpdateAsync(u => u.SetProperty(b => b.NeedsReview, true));
        }

        h.ActingUser = setter;
        var asSetter = Meta(await Controller(h).Get(h.WallId, default)).ToDictionary(m => m.BoulderId);
        Assert.Equal((h.Owner.Id, true, false, true), (asSetter[set.Id].CreatedByUserId, asSetter[set.Id].HasBetaVideo, asSetter[set.Id].NeedsReview, asSetter[set.Id].CanEdit));
        Assert.Equal([setter.Id], asSetter[set.Id].SetterIds);
        Assert.Equal((true, false), (asSetter[plain.Id].NeedsReview, asSetter[plain.Id].CanEdit));

        h.ActingUser = member;
        Assert.All(Meta(await Controller(h).Get(h.WallId, default)), m => Assert.False(m.CanEdit));
        h.ActingUser = h.Owner;
        Assert.All(Meta(await Controller(h).Get(h.WallId, default)), m => Assert.True(m.CanEdit));
    }

    [Fact]
    public async Task MovedHolds_IsWhatTheBoulderPageLists_AndOnlyForThoseWhoMayEdit()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync();
        var setter = await h.AddMemberAsync("setter@test", WallRole.Member);
        var moved = await h.BoulderService.CreateBoulderAsync(h.WallId, "Moved", "6A", [new BoulderHoldInput(holds[0].Id)], setterUserIds: [setter.Id]);
        var markedOnly = await h.BoulderService.CreateBoulderAsync(h.WallId, "Marked only", "6A", [new BoulderHoldInput(holds[1].Id)]);
        var signedOff = await h.BoulderService.CreateBoulderAsync(h.WallId, "Signed off", "6A", [new BoulderHoldInput(holds[1].Id)]);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.Where(b => b.Id != signedOff.Id).ExecuteUpdateAsync(u => u.SetProperty(b => b.NeedsReview, true));

            // Not counted: a lost hold somebody saw since, and a move told at an earlier update.
            var now = (await db.Boulders.SingleAsync(b => b.Id == moved.Id)).Generation;
            db.BoulderHoldMoves.AddRange(
                Move(h.WallId, moved.Id, now, HoldMoveOutcome.Kept),
                Move(h.WallId, moved.Id, now, HoldMoveOutcome.NotFound),
                Move(h.WallId, moved.Id, now, HoldMoveOutcome.NotFound, HoldMoveOutcome.Stayed),
                Move(h.WallId, moved.Id, now - 1, HoldMoveOutcome.Removed),
                Move(h.WallId, signedOff.Id, now, HoldMoveOutcome.Kept));
            await db.SaveChangesAsync();
        }

        var asOwner = Meta(await Controller(h).Get(h.WallId, default)).ToDictionary(m => m.BoulderId, m => m.MovedHolds);
        Assert.Equal((2, 0, 0), (asOwner[moved.Id], asOwner[markedOnly.Id], asOwner[signedOff.Id]));
        foreach (var (id, count) in asOwner)
        {
            Assert.Equal((await h.BoulderService.GetBoulderMovesAsync(id)).Count, count);
        }

        h.ActingUser = setter;
        var asSetter = Meta(await Controller(h).Get(h.WallId, default)).ToDictionary(m => m.BoulderId, m => m.MovedHolds);
        Assert.Equal((2, null, null), (asSetter[moved.Id], asSetter[markedOnly.Id], asSetter[signedOff.Id]));
    }

    [Fact]
    public async Task CanArchive_IsTrueExactlyWhereTheArchiveRouteWorks()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync();
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        foreach (var (name, draft) in new[] { ("Live", false), ("Marked", false), ("Historic", false), ("Marked draft", true), ("Archived", false) })
        {
            await h.BoulderService.CreateBoulderAsync(h.WallId, name, "6A", [new BoulderHoldInput(holds[0].Id)], isDraft: draft);
        }

        await using (var db = h.CreateContext())
        {
            await db.Boulders.Where(b => b.Name.StartsWith("Marked") || b.Name == "Archived").ExecuteUpdateAsync(u => u.SetProperty(b => b.NeedsReview, true));
            await db.Boulders.Where(b => b.Name == "Historic").ExecuteUpdateAsync(u => u.SetProperty(b => b.IsHistoric, true));
            await db.Boulders.Where(b => b.Name == "Archived").ExecuteUpdateAsync(u => u.SetProperty(b => b.IsArchived, true));
        }

        Dictionary<string, Guid> ids;
        await using (var db = h.CreateContext())
        {
            ids = await db.Boulders.ToDictionaryAsync(b => b.Name, b => b.Id);
        }

        var said = Meta(await Controller(h).Get(h.WallId, default)).ToDictionary(m => m.BoulderId, m => m.CanArchive);
        Assert.Equal(["Historic", "Marked"], ids.Where(b => said[b.Value]).Select(b => b.Key).Order());
        foreach (var (name, id) in ids.Where(b => b.Key != "Archived"))
        {
            Assert.Equal((name, said[id]), (name, await Record.ExceptionAsync(() => h.BoulderService.ArchiveBoulderAsync(id)) is null));
        }

        h.ActingUser = member;
        Assert.All(Meta(await Controller(h).Get(h.WallId, default)), m => Assert.False(m.CanArchive));
    }

    [Fact]
    public async Task AnOutsider_Gets404()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using (var db = h.CreateContext())
        {
            var outsider = new User { Identifier = "outsider@test", DisplayName = "Outsider" };
            db.Users.Add(outsider);
            await db.SaveChangesAsync();
            h.ActingUser = outsider;
        }

        Assert.IsType<NotFoundResult>(await Controller(h).Get(h.WallId, default));
    }

    private static BoulderHoldMove Move(Guid wallId, Guid boulderId, int toGeneration, HoldMoveOutcome outcome, HoldMoveOutcome? seen = null) =>
        new()
        {
            WallId = wallId,
            BoulderId = boulderId,
            DistanceMm = 60,
            Outcome = outcome,
            RemeasuredOutcome = seen,
            FromGeneration = toGeneration - 1,
            ToGeneration = toGeneration,
        };

    private static List<DeviceBoulderMeta> Meta(IActionResult result) =>
        Assert.IsType<List<DeviceBoulderMeta>>(Assert.IsType<OkObjectResult>(result).Value);

    private static DeviceBoulderMetaController Controller(WallTestHarness h) =>
        new(h.DbContextFactory, h.CurrentUser)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };
}
