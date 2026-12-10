// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A creator's edit that races another write to the same product: each competitor lands between the edit's read and its
/// save (RaceBeforeTransactionFactory), and the edit is decided again on a fresh read instead of landing on what it read.
/// </summary>
public sealed class HoldProductEditRaceTests
{
    [Fact]
    public async Task AProposalDecidedMidEdit_IsNotLost_TheEditOpensANewProposal()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var product = await ApprovedProductAsync(h);
        await Service(h).UpdateAsync(product.Id, "Jug XL", "https://example.com/xl");

        var saved = await Racing(h, product.Id, row => row.ApplyProposal()).UpdateAsync(product.Id, "Jug XXL", "https://example.com/xxl");

        Assert.Equal(("Jug XL", "https://example.com/xl"), (saved.Name, saved.BuyUrl));
        Assert.Equal((HoldApproval.Waiting, "Jug XXL", "https://example.com/xxl"), (saved.Proposal!.Approval, saved.Proposal.Name, saved.Proposal.BuyUrl));
    }

    [Fact]
    public async Task AnEditOfAProductMergedMidEdit_GoesToTheProductItBecame()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var from = await Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug");
        var into = await Service(h).EnsureAsync(h.WallId, "Euro Holds", "Big Jug");

        var saved = await Racing(h, from.Id, row => row.MergedIntoId = into.Id).UpdateAsync(from.Id, "Huge Jug", "https://example.com/huge");

        Assert.Equal((into.Id, "Huge Jug"), (saved.Id, saved.Name));
        await using var db = h.CreateContext();
        Assert.Equal("Jug", (await db.HoldProducts.SingleAsync(p => p.Id == from.Id)).Name);
    }

    [Fact]
    public async Task TwoEditsThatBothOpenAProposal_KeepEachOthersChanges()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var product = await ApprovedProductAsync(h);

        // The other edit opens the proposal with a new name; this one proposes a picture and must not copy the live name over it.
        var saved = await Racing(h, product.Id, row =>
        {
            row.OpenProposal();
            row.ProposedName = "Jug XL";
        }).SetImageAsync(product.Id, HoldProductServiceTests.Picture(64));

        Assert.Equal("Jug XL", saved.Proposal!.Name);
        Assert.NotNull(saved.Proposal.ImageSha);
        Assert.Equal("Jug", saved.Name);
    }

    private static HoldProductService Service(WallTestHarness h) => HoldProductServiceTests.Service(h);

    private static HoldProductService Racing(WallTestHarness h, Guid productId, Action<HoldProduct> competitor) =>
        new(
            new RaceBeforeTransactionFactory(h.DbContextFactory.ConnectionString, db => competitor(db.HoldProducts.Single(p => p.Id == productId))),
            h.CurrentUser,
            Substitute.For<IKioskContext>(),
            NullLogger<HoldProductService>.Instance);

    // A product of the acting (non-admin) owner that an app admin approved: the owner's edits of it become proposals.
    private static async Task<HoldProductView> ApprovedProductAsync(WallTestHarness h)
    {
        var product = await Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug");
        await Service(h).UpdateAsync(product.Id, "Jug", "https://example.com/jug");
        await using var db = h.CreateContext();
        await db.HoldProducts.Where(p => p.Id == product.Id).ExecuteUpdateAsync(u => u.SetProperty(p => p.Approval, HoldApproval.Approved));
        return product;
    }
}
