// <copyright file="HoldLinkOnePerPanelTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A hold is linked to at most one hold on any other photo: confirming a panel and carrying links through a wall update
/// never give a hold a second link to one panel. The manual and the suggested paths are covered with their own tests.
/// </summary>
public class HoldLinkOnePerPanelTests
{
    [Fact]
    public async Task ConfirmPanel_SecondLinkToOnePanel_IsSkipped()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var live = await AddPanelAsync(h, col: 0, staged: false);
        var first = await AddHoldAsync(h, live, generation: 0);
        var second = await AddHoldAsync(h, live, generation: 0);
        var staged = await AddPanelAsync(h, col: 1, staged: true, generation: 0);
        var fresh = await AddHoldAsync(h, staged, generation: 0);
        var service = new WallPanelService(
            h.DbContextFactory, h.CurrentUser, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallPanelService>.Instance);

        await service.ConfirmPanelAsync(h.WallId, staged, [new ConfirmedLink(first, fresh, false), new ConfirmedLink(second, fresh, false)], []);

        await using var db = h.CreateContext();
        var link = await db.HoldLinks.SingleAsync(l => l.WallId == h.WallId);
        Assert.Equal((first, fresh), (link.HoldAId, link.HoldBId));
    }

    [Fact]
    public async Task Promote_CarriedLinkClashingWithTheUpdatesLink_BecomesALookOverCard()
    {
        using var h = new WallTestHarness();
        var oldCentre = (await h.SeedWallAsync(holdCount: 1))[0];
        var oldPanel = await AddPanelAsync(h, col: 1, staged: false);
        var oldNeighbour = await AddHoldAsync(h, oldPanel, generation: 0);
        await using (var db = h.CreateContext())
        {
            db.HoldLinks.Add(new HoldLink { WallId = h.WallId, HoldAId = oldCentre.Id, HoldBId = oldNeighbour });
            await db.SaveChangesAsync();
        }

        var centre = await AddPanelAsync(h, col: 0, staged: true);
        var stagedCentre = await AddHoldAsync(h, centre, generation: 1);
        var neighbour = await AddPanelAsync(h, col: 1, staged: true);
        var stagedTwin = await AddHoldAsync(h, neighbour, generation: 1);
        var otherHold = await AddHoldAsync(h, neighbour, generation: 1);
        var service = new WallBigUpdateService(
            h.DbContextFactory, h.CurrentUser, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallBigUpdateService>.Instance);

        // The update links the centre hold to ANOTHER hold of the neighbour photo than the old link's carried end.
        await service.PromoteAsync(h.WallId, new BigUpdateConfirmation(
            [new CarryoverDecision(oldCentre.Id, CarryKind.Carried, stagedCentre), new CarryoverDecision(oldNeighbour, CarryKind.Carried, stagedTwin)],
            [],
            [],
            [new NeighbourLinkSet(neighbour, [new ConfirmedLink(stagedCentre, otherHold, false)], [])]));

        await using var check = h.CreateContext();
        var link = await check.HoldLinks.SingleAsync(l => l.WallId == h.WallId);
        Assert.Equal((stagedCentre, otherHold), (link.HoldAId, link.HoldBId));
        var card = await check.WallLookOverFindings.SingleAsync(f => f.WallId == h.WallId && f.Kind == LookOverFindingKind.UnsureLink);
        Assert.Equal((otherHold, stagedCentre), (card.HoldId, card.OtherHoldId));
    }

    private static async Task<Guid> AddPanelAsync(WallTestHarness h, int col, bool staged, int generation = 1)
    {
        await using var db = h.CreateContext();
        var panel = new WallPanel
        {
            WallId = h.WallId,
            Col = col,
            Row = 0,
            Photo = staged ? null : [7, 8, 9],
            PhotoContentType = staged ? null : "image/jpeg",
            StagedPhoto = staged ? [1, 2, 3] : null,
            StagedPhotoContentType = staged ? "image/jpeg" : null,
            Generation = staged ? generation : 0,
        };
        db.WallPanels.Add(panel);
        await db.SaveChangesAsync();
        return panel.Id;
    }

    private static async Task<Guid> AddHoldAsync(WallTestHarness h, Guid panelId, int generation)
    {
        await using var db = h.CreateContext();
        var count = await db.Holds.CountAsync(x => x.WallPanelId == panelId);
        var hold = new Hold
        {
            WallId = h.WallId,
            WallPanelId = panelId,
            X = 0.2 + (0.2 * count),
            Y = 0.3,
            Radius = 0.02,
            Generation = generation,
            IsAutoDetected = generation > 0,
        };
        db.Holds.Add(hold);
        await db.SaveChangesAsync();
        return hold.Id;
    }
}
