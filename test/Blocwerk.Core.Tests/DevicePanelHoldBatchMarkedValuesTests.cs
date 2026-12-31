// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.DevicePanelHoldsControllerTests;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A hold marked changed forgets the pull, squeeze and product it had, but keeps what the same batch's update sent.
/// The edge hold of the fixture has a twin on the more peripheral panel.
/// </summary>
public sealed class DevicePanelHoldBatchMarkedValuesTests
{
    private static readonly JsonSerializerOptions Api = new JsonOptions().JsonSerializerOptions;

    [Fact]
    public async Task WhatTheUpdateSends_SurvivesTheMark_AlsoOnTheTwin()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var product = await SeedAsync(f);
        var fields = $$"""
            "pull": { "dx": -0.1, "dy": 0.05 }, "squeeze": { "dx": 0.2, "dy": 0 }, "productId": "{{product}}"
            """;

        await SaveAsync(f, fields, 200);

        foreach (var hold in await EdgeAndTwinAsync(f))
        {
            Assert.True(hold.NeedsReview);
            Assert.Equal((-0.1, 0.05, 0.2, 0.0, (Guid?)product), Values(hold));
        }
    }

    [Fact]
    public async Task ASetNameAndMountTheUpdateSends_SurviveTheMark()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var product = await SeedAsync(f);
        var member = Guid.NewGuid();
        await using (var db = f.Harness.CreateContext())
        {
            var stored = await db.HoldProducts.SingleAsync();
            (stored.Approval, stored.SetMembers) = (Enums.HoldApproval.Approved, [new HoldSetMember(member, "A")]);
            await db.SaveChangesAsync();
        }

        await SaveAsync(f, $$"""
            "productId": "{{product}}", "setMemberId": "{{member}}", "mount": ["Bolt"]
            """, 200);

        var hold = await f.LoadHoldAsync(f.Edge.Id);
        Assert.True(hold.NeedsReview);
        Assert.Equal((product, member, HoldMounts.Bolt), (hold.HoldProductId, hold.SetMemberId, hold.Mount));
    }

    [Fact]
    public async Task ASetNameSentOnItsOwn_KeepsTheProductThroughTheMark()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var product = await SeedAsync(f);
        var member = Guid.NewGuid();
        await using (var db = f.Harness.CreateContext())
        {
            var stored = await db.HoldProducts.SingleAsync();
            (stored.Approval, stored.SetMembers) = (Enums.HoldApproval.Approved, [new HoldSetMember(member, "A")]);
            await db.SaveChangesAsync();
        }

        await SaveAsync(f, $$"""
            "setMemberId": "{{member}}"
            """, 200);

        var hold = await f.LoadHoldAsync(f.Edge.Id);
        Assert.Equal((product, member), (hold.HoldProductId, hold.SetMemberId));
    }

    [Theory]
    [InlineData("\"pull\": { \"dx\": -0.1, \"dy\": 0.05 }", -0.1)]
    [InlineData("\"pull\": null", null)]
    [InlineData("\"color\": \"red\"", null)]
    public async Task WhatTheHoldHadBefore_IsForgotten_AndAClearedValueStaysCleared(string fields, double? pull)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await SeedAsync(f);

        await SaveAsync(f, fields, 200);

        foreach (var hold in await EdgeAndTwinAsync(f))
        {
            Assert.Equal(pull, hold.PullDx);
            Assert.Null(hold.GetSqueeze());
            Assert.Null(hold.HoldProductId);
        }
    }

    [Theory]
    [InlineData("\"expectedRevision\": 999", 409)]
    [InlineData("\"name\": \"0123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789\"", 400)]
    public async Task AStaleOrRefusedUpdate_WritesNothingAfterTheMark(string why, int status)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await SeedAsync(f);

        await SaveAsync(f, "\"pull\": { \"dx\": -0.1, \"dy\": 0.05 }, " + why, status);

        var hold = await f.LoadHoldAsync(f.Edge.Id);
        Assert.True(hold.NeedsReview);
        Assert.Null(hold.GetPull());
    }

    private static (double?, double?, double?, double?, Guid?) Values(Hold h) =>
        (h.PullDx, h.PullDy, h.SqueezeDx, h.SqueezeDy, h.HoldProductId);

    private static async Task SaveAsync(PanelCropFixture f, string fields, int status)
    {
        var json = $$"""
            { "updated": [{ "id": "{{f.Edge.Id}}", "keepAbsent": true, {{fields}} }], "markedChanged": ["{{f.Edge.Id}}"] }
            """;
        var body = JsonSerializer.Deserialize<DevicePanelHoldBatchRequest>(json, Api)!;
        var answer = Assert.IsAssignableFrom<ObjectResult>(await Controller(f).Save(f.Harness.WallId, f.PanelId, body, default));
        Assert.Equal(status, answer.StatusCode ?? 200);
    }

    private static async Task<List<Hold>> EdgeAndTwinAsync(PanelCropFixture f)
    {
        await using var db = f.Harness.CreateContext();
        var link = await db.HoldLinks.SingleAsync(l => l.HoldAId == f.Edge.Id);
        return await db.Holds.AsNoTracking().Where(h => h.Id == f.Edge.Id || h.Id == link.HoldBId).ToListAsync();
    }

    /// <summary>A pull, squeeze and product from before, on the edge hold.</summary>
    private static async Task<Guid> SeedAsync(PanelCropFixture f)
    {
        await using var db = f.Harness.CreateContext();
        var maker = new HoldManufacturer { Name = "Maker" };
        var product = new HoldProduct { ManufacturerId = maker.Id, Name = "Jug" };
        db.Add(maker);
        db.Add(product);
        var edge = await db.Holds.FindAsync(f.Edge.Id);
        (edge!.PullDx, edge.PullDy, edge.SqueezeDx, edge.SqueezeDy, edge.HoldProductId) = (0.1, 0.2, 0.3, 0.4, product.Id);
        await db.SaveChangesAsync();
        return product.Id;
    }
}
