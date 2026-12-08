// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.LookOver;
using Blocwerk.Core.ScanCarry;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.ScanCarry;

/// <summary>A scan update from staging to promote: only agreed links are made, the rest waits for a person.</summary>
public class ScanUpdateFlowTests
{
    [Fact]
    public async Task AWallWhoseFormerSettingSaysPanels_TakesTheScanUpdate()
    {
        using var h = new WallTestHarness();
        var w = await ScanUpdateWall.SeedAsync(h, mode: WallUpdateMode.Panels);

        await w.StageAsync();

        await using var db = h.CreateContext();
        Assert.Single(await db.WallUpdateSessions.ToListAsync());
    }

    [Fact]
    public async Task AnotherModel_OrAPanelLeftOut_IsRefused()
    {
        using var h = new WallTestHarness();
        var w = await ScanUpdateWall.SeedAsync(h);
        await using var db = h.CreateContext();
        (await db.WallGeometryModels.SingleAsync()).IsActive = false;
        await db.SaveChangesAsync();
        Assert.Equal(WallBigUpdateService.ScanOfAnotherModel, (await Assert.ThrowsAsync<UserFacingException>(w.StageAsync)).Message);

        (await db.WallGeometryModels.SingleAsync()).IsActive = true;
        db.WallPanels.Add(new WallPanel { WallId = w.WallId, Col = 1, Photo = [2], PhotoContentType = "image/jpeg", Generation = 2 });
        await db.SaveChangesAsync();
        Assert.Equal(WallBigUpdateService.ScanNeedsEveryPanel, (await Assert.ThrowsAsync<UserFacingException>(w.StageAsync)).Message);
    }

    [Fact]
    public async Task PairsStand_AnExtremeOneIsAsked_TheMissingOneStaysKeptAsToday()
    {
        using var h = new WallTestHarness();
        var w = await ScanUpdateWall.SeedAsync(h);
        await w.StageAsync();

        var session = await w.Service.ResumeAsync(w.WallId);

        Assert.Equal(10, session.Carryover.Count);
        var asked = Assert.Single(session.ScanProposals!);
        Assert.Equal((w.Old[5], ScanReason.Size), (asked.OldId, asked.Reason));
        Assert.Contains(w.Old[11], session.RemovedCandidateHoldIds);
        await w.RecordAsync(session);
        Assert.Equal(asked.NewId, (await w.CardAsync(5)).StagedHoldId);
    }

    [Fact]
    public async Task APhotoUpdate_OfTheSameWall_IsNotTouched()
    {
        using var h = new WallTestHarness();
        var w = await ScanUpdateWall.SeedAsync(h);
        await w.Service.StageAsync(w.WallId, [new BigUpdatePhoto([1, 2, 3], "image/jpeg", 0, 0)]);

        var session = await w.Service.ResumeAsync(w.WallId);

        Assert.Equal(11, session.Carryover.Count);
        Assert.Null(session.ScanProposals);
    }

    [Fact]
    public async Task AHoldNobodyFound_IsPromotedAsToday_KeptAndUnconfirmed()
    {
        using var h = new WallTestHarness();
        var w = await ScanUpdateWall.SeedAsync(h);
        await w.StageAsync();
        await w.RecordAsync(await w.Service.ResumeAsync(w.WallId));

        await w.ApplyAsync();

        await using var db = h.CreateContext();
        Assert.Equal(3, (await db.Holds.SingleAsync(x => x.Id == db.HoldGenerationLinks.Single(l => l.OldHoldId == w.Old[11]).NewHoldId)).KeptUnconfirmedGeneration);
    }

    [Fact]
    public async Task Promote_RepointsTheAgreedBoulders()
    {
        using var h = new WallTestHarness();
        var w = await ScanUpdateWall.SeedAsync(h);
        await w.StageAsync();
        var session = await w.Service.ResumeAsync(w.WallId);
        await w.RecordAsync(session);

        await w.ApplyAsync();

        await using var db = h.CreateContext();
        foreach (var pair in session.Carryover)
        {
            var boulder = w.Boulders[w.Old.IndexOf(pair.OldHoldId)];
            Assert.Equal(pair.NewHoldId, (await db.BoulderHolds.SingleAsync(x => x.BoulderId == boulder)).HoldId);
        }

        Assert.Equal(12, await db.HoldGenerationLinks.Select(l => l.NewHoldId).Distinct().CountAsync());
    }

    [Fact]
    public async Task UntilAnswered_AnUncertainHold_StaysAsItWas_WithItsBoulder()
    {
        const int i = 5;
        using var h = new WallTestHarness();
        var w = await ScanUpdateWall.SeedAsync(h);
        await w.StageAsync();
        await w.RecordAsync(await w.Service.ResumeAsync(w.WallId));

        await w.ApplyAsync();

        await using var db = h.CreateContext();
        var now = await db.Holds.SingleAsync(x => x.Id == db.BoulderHolds.Single(b => b.BoulderId == w.Boulders[i]).HoldId);
        Assert.Equal((3, $"hold {i}", false, (int?)null, false), (now.Generation, now.Name, now.NeedsReview, now.KeptUnconfirmedGeneration, now.IsVirtual));
        Assert.Equal(ScanUpdateWall.X(i), now.X, 3);
        Assert.Equal(ScanUpdateWall.Y(i), now.Y, 3);
        Assert.Equal(0.0075, now.Radius, 4);
        var boulder = await db.Boulders.SingleAsync(b => b.Id == w.Boulders[i]);
        Assert.Equal((false, false, false), (boulder.NeedsReview, boulder.IsHistoric, boulder.IsArchived));
        var finding = await db.WallLookOverFindings.SingleAsync(f => f.OldHoldId == w.Old[i]);
        Assert.Equal((LookOverFindingKind.ScanUnsure, LookOverFindingStatus.Open, (Guid?)now.Id), (finding.Kind, finding.Status, finding.HoldId));
        Assert.NotNull(finding.OtherHoldId);

        // The card says which scan rule asked (hold 5 is asked for its size, see the first test).
        Assert.Equal(nameof(ScanReason.Size), finding.DiscardReason);
    }

    [Fact]
    public async Task ACentrePairTakenApart_KeepsItsNewHold_WhichStaysLive_AsTheScansGuess()
    {
        using var h = new WallTestHarness();
        var w = await ScanUpdateWall.SeedAsync(h);
        await w.StageAsync();
        var session = await w.Service.ResumeAsync(w.WallId);
        var asked = Assert.Single(session.ScanProposals!);

        // Neither carried nor a new hold, the promote would delete the detection as one nobody reviewed.
        Assert.Contains(asked.NewId, session.NewCenterHoldIds);
        await w.RecordAsync(session);
        await w.ApplyAsync();

        await using var db = h.CreateContext();
        var detection = await db.Holds.SingleOrDefaultAsync(x => x.Id == asked.NewId);
        Assert.Equal(3, detection?.Generation);
        Assert.Equal(asked.NewId, (await db.WallLookOverFindings.SingleAsync(f => f.OldHoldId == asked.OldId)).OtherHoldId);
    }

    [Fact]
    public async Task InTheLookOver_ItIsThisHold_LinksTheBoulder_ButNeverOntoAHoldThatIsTaken()
    {
        using var h = new WallTestHarness();
        var w = await ScanUpdateWall.SeedAsync(h);
        await w.StageAsync();
        await w.RecordAsync(await w.Service.ResumeAsync(w.WallId));
        await w.ApplyAsync();
        var lookOver = LookOver.LookOverFixture.Service(h);
        WallLookOverFinding asked;
        await using (var db = h.CreateContext())
        {
            asked = await db.WallLookOverFindings.SingleAsync(f => f.OldHoldId == w.Old[5]);
        }

        var taken = (await w.LinkedAsync(3))!.Value;
        Assert.Equal(WallLookOverService.AlreadyGiven, (await Assert.ThrowsAsync<UserFacingException>(() =>
            lookOver.ReassignAsync(w.WallId, asked.Id, taken, [w.Boulders[5]]))).Message);

        await lookOver.ReassignAsync(w.WallId, asked.Id, asked.OtherHoldId!.Value, [w.Boulders[5]]);

        Assert.Equal(asked.OtherHoldId, await w.LinkedAsync(5));
    }

    [Fact]
    public async Task BeforePublishing_AProposalIsNotAnswered()
    {
        using var h = new WallTestHarness();
        var w = await ScanUpdateWall.SeedAsync(h);
        await w.StageAsync();
        await w.RecordAsync(await w.Service.ResumeAsync(w.WallId));
        var card = await w.CardAsync(5);

        await Assert.ThrowsAsync<UserFacingException>(() =>
            w.Sessions.DecideUpdateExceptionAsync(w.WallId, card.Id, UpdateExceptionAnswer.Keep));
    }
}
