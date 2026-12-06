// <copyright file="HoldLinkMergeClashTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldLinks;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Two holds that become one must not leave the one that stays linked to two holds on another photo: a wall update that
/// carries two old holds onto one successor asks about it instead, a hand merge is refused. A pair of old links that was
/// already like that before is carried as it is.
/// </summary>
public class HoldLinkMergeClashTests
{
    [Fact]
    public async Task Carry_TwoOldHoldsMergedOntoOneSuccessor_KeepsOneLink_AndAsksAboutIt()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (p0, p1) = (await AddPanelAsync(h, 0), await AddPanelAsync(h, 1));
        var (oldA, oldB, successor) = (await AddHoldAsync(h, p0), await AddHoldAsync(h, p0), await AddHoldAsync(h, p0));
        var (x, y) = (await AddHoldAsync(h, p1), await AddHoldAsync(h, p1));
        var cards = new List<LinkClashCard>();
        var ledger = await LedgerAsync(h, cards, oldA, oldB, successor, x, y);

        Assert.True(ledger.TryAdd((successor, x), (oldA, x)));
        Assert.False(ledger.TryAdd((successor, y), (oldB, y)));

        Assert.Equal(new LinkClashCard((successor, x), y, HoldLinkKind.Same), Assert.Single(cards));
    }

    [Fact]
    public async Task Carry_OldLinksThatAlreadySharedAPanel_AreCarriedAsTheyAre()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (p0, p1) = (await AddPanelAsync(h, 0), await AddPanelAsync(h, 1));
        var (oldA, oldB, newA, newB) = (await AddHoldAsync(h, p0), await AddHoldAsync(h, p0), await AddHoldAsync(h, p0), await AddHoldAsync(h, p0));
        var (oldY, newY) = (await AddHoldAsync(h, p1), await AddHoldAsync(h, p1));
        var cards = new List<LinkClashCard>();
        var ledger = await LedgerAsync(h, cards, oldA, oldB, newA, newB, oldY, newY);

        Assert.True(ledger.TryAdd((newA, newY), (oldA, oldY)));
        Assert.True(ledger.TryAdd((newB, newY), (oldB, oldY)));

        Assert.Empty(cards);
    }

    [Fact]
    public async Task HandMerge_OfTwoHoldsLinkedToDifferentHoldsOnOnePhoto_IsRefused()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (p0, p1) = (await AddPanelAsync(h, 0), await AddPanelAsync(h, 1));
        var (kept, removed) = (await AddHoldAsync(h, p0), await AddHoldAsync(h, p0));
        var (x, y) = (await AddHoldAsync(h, p1), await AddHoldAsync(h, p1));
        await LinkAsync(h, kept, x);
        await LinkAsync(h, removed, y);

        await using var db = h.CreateContext();
        await Assert.ThrowsAsync<UserFacingException>(() => HoldRelinking.RepointHoldLinksAsync(db, kept, removed, CancellationToken.None));
    }

    [Fact]
    public async Task HandMerge_OfHoldsLinkedToDifferentPhotos_MovesTheLink()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (p0, p1, p2) = (await AddPanelAsync(h, 0), await AddPanelAsync(h, 1), await AddPanelAsync(h, 2));
        var (kept, removed) = (await AddHoldAsync(h, p0), await AddHoldAsync(h, p0));
        var (x, z) = (await AddHoldAsync(h, p1), await AddHoldAsync(h, p2));
        await LinkAsync(h, kept, x);
        await LinkAsync(h, removed, z);

        await using var db = h.CreateContext();
        await HoldRelinking.RepointHoldLinksAsync(db, kept, removed, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.Equal(2, await db.HoldLinks.CountAsync(l => l.HoldAId == kept || l.HoldBId == kept));
    }

    private static async Task<HoldLinkLedger> LedgerAsync(WallTestHarness h, List<LinkClashCard> cards, params Guid[] holds)
    {
        var ledger = new HoldLinkLedger(cards);
        await using var db = h.CreateContext();
        await ledger.LearnPanelsAsync(db, holds);
        return ledger;
    }

    private static async Task LinkAsync(WallTestHarness h, Guid a, Guid b)
    {
        await using var db = h.CreateContext();
        db.HoldLinks.Add(new HoldLink { WallId = h.WallId, HoldAId = a, HoldBId = b });
        await db.SaveChangesAsync();
    }

    private static async Task<Guid> AddPanelAsync(WallTestHarness h, int col)
    {
        await using var db = h.CreateContext();
        var panel = new WallPanel { WallId = h.WallId, Col = col, Row = 0, Photo = [1, 2, 3], PhotoContentType = "image/jpeg" };
        db.WallPanels.Add(panel);
        await db.SaveChangesAsync();
        return panel.Id;
    }

    private static async Task<Guid> AddHoldAsync(WallTestHarness h, Guid panelId)
    {
        await using var db = h.CreateContext();
        var hold = new Hold { WallId = h.WallId, WallPanelId = panelId, X = 0.3, Y = 0.3, Radius = 0.02 };
        db.Holds.Add(hold);
        await db.SaveChangesAsync();
        return hold.Id;
    }
}
