// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A hold's turn, hand and arrow choice through the editor's edit: written, kept when left out, refused when wrong or for
/// somebody who may not edit the wall's holds, dropped with another product, and forgotten by a "changed" mark.
/// </summary>
public sealed class HoldGripEditTests
{
    [Fact]
    public async Task AnEdit_WritesThem_CountsTheRevision_KeepsThemWhenLeftOut_AndForgetsTheTurnOnNull()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        var revision = (await ReadAsync(h, hold.Id)).Revision;

        await h.WallService.UpdateHoldAsync(hold.Id, Said(hold, turn: 370));
        var set = await ReadAsync(h, hold.Id);
        Assert.Equal((10.0, HoldForHand.Left, true, revision + 1), (set.TurnDeg, set.ForHand, set.UseWallArrow, set.Revision));

        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Color = "blue" });
        var kept = await ReadAsync(h, hold.Id);
        Assert.Equal((10.0, HoldForHand.Left, true), (kept.TurnDeg, kept.ForHand, kept.UseWallArrow));

        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Turn = FieldUpdate<double?>.Set(null) });
        var cleared = await ReadAsync(h, hold.Id);
        Assert.Equal((null, HoldForHand.Left), (cleared.TurnDeg, cleared.ForHand));
    }

    [Fact]
    public async Task ATurnThatIsNoNumber_OrAHandThatIsNone_IsRefused_AndNothingChanges()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];

        await Assert.ThrowsAsync<UserFacingException>(() => h.WallService.UpdateHoldAsync(hold.Id, Said(hold, turn: double.NaN)));
        await Assert.ThrowsAsync<UserFacingException>(() =>
            h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { ForHand = FieldUpdate<HoldForHand>.Set((HoldForHand)9) }));

        var after = await ReadAsync(h, hold.Id);
        Assert.Equal((null, HoldForHand.NotSaid, false), (after.TurnDeg, after.ForHand, after.UseWallArrow));
    }

    [Fact]
    public async Task AMember_MayNotWriteThem()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        h.ActingUser = await h.AddMemberAsync("member@test", WallRole.Member);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.WallService.UpdateHoldAsync(hold.Id, Said(hold, turn: 10)));

        Assert.Null((await ReadAsync(h, hold.Id)).TurnDeg);
    }

    [Fact]
    public async Task ASecondPersonsSave_OfAHoldChangedSince_IsRefused()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        var read = (await ReadAsync(h, hold.Id)).Revision;
        await h.WallService.UpdateHoldAsync(hold.Id, Said(hold, turn: 10) with { ExpectedRevision = read });

        await Assert.ThrowsAsync<HoldRevisionConflictException>(() =>
            h.WallService.UpdateHoldAsync(hold.Id, Said(hold, turn: 20) with { ExpectedRevision = read }));

        Assert.Equal(10, (await ReadAsync(h, hold.Id)).TurnDeg);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherProductOrSetHold_ForgetsTheTurn_NotTheHandOrTheArrowChoice(bool otherMember)
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        var (first, second, member) = await SeedProductsAsync(h);
        await h.WallService.UpdateHoldAsync(hold.Id, Said(hold, turn: 10) with { Product = FieldUpdate<Guid?>.Set(first) });
        Assert.Equal(10, (await ReadAsync(h, hold.Id)).TurnDeg);

        var other = otherMember
            ? Edit(hold) with { SetMember = FieldUpdate<Guid?>.Set(member) }
            : Edit(hold) with { Product = FieldUpdate<Guid?>.Set(second) };
        await h.WallService.UpdateHoldAsync(hold.Id, other);

        var after = await ReadAsync(h, hold.Id);
        Assert.Equal((null, HoldForHand.Left, true), (after.TurnDeg, after.ForHand, after.UseWallArrow));
    }

    [Fact]
    public async Task MarkingTheHoldChanged_ForgetsAllThree_AlsoWhenTheSameSaveSaidThem()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        await h.WallService.UpdateHoldAsync(hold.Id, Said(hold, turn: 10));

        await h.WallService.MarkHoldModifiedAsync(hold.Id);
        var marked = await ReadAsync(h, hold.Id);
        Assert.Equal((null, HoldForHand.NotSaid, false), (marked.TurnDeg, marked.ForHand, marked.UseWallArrow));

        var again = HoldEditAfterChange.Of(null, null, null, turn: 30, forHand: HoldForHand.Both, useWallArrow: true)!;
        await h.WallService.UpdateHoldAsync(hold.Id, again);
        var rewritten = await ReadAsync(h, hold.Id);
        Assert.Equal((30.0, HoldForHand.Both, true), (rewritten.TurnDeg, rewritten.ForHand, rewritten.UseWallArrow));
        Assert.Null(HoldEditAfterChange.Of(null, null, null));
    }

    [Fact]
    public async Task TheAppsBatch_ThatMarksAHoldChanged_KeepsWhatItSaidInTheSameSave()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var json = $$"""
            { "updated": [{ "id": "{{f.Centre.Id}}", "keepAbsent": true, "turn": 45, "forHand": "Right", "useWallArrow": true }],
              "markedChanged": ["{{f.Centre.Id}}"] }
            """;
        var body = JsonSerializer.Deserialize<DevicePanelHoldBatchRequest>(json, new JsonOptions().JsonSerializerOptions)!;

        await DevicePanelHoldsControllerTests.Controller(f).Save(f.Harness.WallId, f.PanelId, body, default);

        var after = await f.LoadHoldAsync(f.Centre.Id);
        Assert.True(after.MarkedChanged, "marked");
        Assert.Equal((45.0, HoldForHand.Right, true), (after.TurnDeg, after.ForHand, after.UseWallArrow));
    }

    [Fact]
    public void TheUndoPrint_SeesEachOfThem_AndIsUnchangedWithout()
    {
        var plain = new Hold { X = 0.3, Y = 0.4, Radius = 0.02 };
        Hold With(Action<Hold> change)
        {
            var hold = new Hold { X = 0.3, Y = 0.4, Radius = 0.02 };
            change(hold);
            return hold;
        }

        string[] prints =
        [
            WallStateReader.Print(plain),
            WallStateReader.Print(With(x => x.TurnDeg = 0)),
            WallStateReader.Print(With(x => x.ForHand = HoldForHand.Left)),
            WallStateReader.Print(With(x => x.ForHand = HoldForHand.Right)),
            WallStateReader.Print(With(x => x.UseWallArrow = true)),
        ];

        // The print of a hold without them, as it was before these fields: an undo recorded earlier still matches.
        Assert.Equal(PrintBefore, prints[0]);
        Assert.Equal(prints.Length, prints.Distinct().Count());
    }

    private const string PrintBefore = "393405d00d9ef8df";

    private static HoldEdit Edit(Hold hold) => new() { X = hold.X, Y = hold.Y, Radius = hold.Radius };

    private static HoldEdit Said(Hold hold, double turn) => Edit(hold) with
    {
        Turn = FieldUpdate<double?>.Set(turn),
        ForHand = FieldUpdate<HoldForHand>.Set(HoldForHand.Left),
        UseWallArrow = FieldUpdate<bool>.Set(true),
    };

    private static async Task<(Guid First, Guid Second, Guid Member)> SeedProductsAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var maker = new HoldManufacturer { Name = "Maker" };
        var member = Guid.NewGuid();
        var first = new HoldProduct
        {
            ManufacturerId = maker.Id, Name = "Set", Approval = HoldApproval.Approved, SetMembers = [new HoldSetMember(member, "A")],
        };
        var second = new HoldProduct { ManufacturerId = maker.Id, Name = "Jug", Approval = HoldApproval.Approved };
        db.AddRange(maker, first, second);
        await db.SaveChangesAsync();
        return (first.Id, second.Id, member);
    }

    private static async Task<Hold> ReadAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Holds.AsNoTracking().SingleAsync(x => x.Id == id);
    }
}
