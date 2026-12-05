// <copyright file="FittingInsideDetectionServiceTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.ScanCarry;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.HoldLookFixture;

namespace Blocwerk.Core.Tests.Triage;

/// <summary>
/// Patrick's decision on proposal 2 (5 Dec 2026), through the real session: a detection dropped as inside an old hold the
/// matcher did not find again, that fits that hold (place, outline, colour),
/// becomes the old hold's new hold. Off boulders it is linked like a twin the matcher found, when the old photo also shows
/// the same there; on a hold boulders use it is asked, with the detection offered as the hold found again, whatever the
/// old photo says (a person decides).
/// </summary>
public class FittingInsideDetectionServiceTests
{
    private const string Orange = """{"version":1,"l":76,"a":143,"b":146}""";

    // The target is made larger here (radius 0.06 at 0.6 / 0.5), so a detection can lie beyond the test matcher's reach
    // (0.01) and still within a fit's (0.35 of the radius): 0.015 off, about its size.
    private const double TargetRadius = 0.06;

    private const double FitX = 0.615;

    [Fact]
    public async Task OnAHoldBouldersUse_ItIsAsked_WithTheDetectionOffered()
    {
        using var h = new WallTestHarness();
        var (w, extra) = await SeedAsync(h, onBoulder: true);

        var session = await w.Service.ResumeAsync(w.WallId);

        Assert.False(session.SuggestedNewDiscards!.ContainsKey(extra));
        Assert.DoesNotContain(session.Carryover, p => p.OldHoldId == w.TargetId);
        var asked = Assert.Single(session.ScanProposals!);
        Assert.Equal((w.TargetId, extra, ScanReason.FitsKeptHold), (asked.OldId, asked.NewId, asked.Reason));
        var quick = QuickUpdateDefaults.Build(session, w.StagedByPanel);
        Assert.Contains(extra, quick.AcceptedNewCentreHoldIds);
        var card = Assert.Single(UpdateExceptionBuilder.Build(session, quick), c => c.OldHoldId == w.TargetId);
        Assert.Equal((UpdateExceptionKind.ScanLinkProposal, (Guid?)extra, (double?)0.9), (card.Kind, card.StagedHoldId, card.Confidence));
        Assert.Contains(extra, session.NewCenterHoldIds);
    }

    [Fact]
    public async Task OffBoulders_ItIsLinked_LikeATwinTheMatcherFound()
    {
        using var h = new WallTestHarness();
        var (w, extra) = await SeedAsync(h, onBoulder: false);

        var session = await w.Service.ResumeAsync(w.WallId);

        Assert.False(session.SuggestedNewDiscards!.ContainsKey(extra));
        // The fit's link (residual 0), not one the test matcher made (residual 1): the detection lies beyond its reach.
        Assert.Contains(session.Carryover, p => p.OldHoldId == w.TargetId && p.NewHoldId == extra && !p.Unsure && p.ResidualPx == 0);
        Assert.DoesNotContain(extra, session.NewCenterHoldIds);
        Assert.Null(session.ScanProposals);
        Assert.DoesNotContain(w.TargetId, session.NotFoundAgain?.Keys ?? []);
        var quick = QuickUpdateDefaults.Build(session, w.StagedByPanel);
        Assert.Equal(extra, quick.Carryover.Single(d => d.OldHoldId == w.TargetId).NewHoldId);
        Assert.DoesNotContain(UpdateExceptionBuilder.Build(session, quick), c => c.OldHoldId == w.TargetId);
    }

    [Fact]
    public async Task OnAHoldBouldersUse_ItIsOffered_EvenWhenTheOldPhotoLooksDifferent_AndTheLookOverAsksPlainly()
    {
        using var h = new WallTestHarness();
        var (w, extra) = await SeedAsync(h, onBoulder: true);
        w.Probe.Set(FitX, TargetY, 0.3);

        var session = await w.Service.ResumeAsync(w.WallId);
        await RecordAsync(w, session);
        await PromoteAsync(w, session);

        var asked = Assert.Single(session.ScanProposals!);
        Assert.Equal((w.TargetId, extra, ScanReason.FitsKeptHold), (asked.OldId, asked.NewId, asked.Reason));
        await using var db = h.CreateContext();
        var finding = await db.WallLookOverFindings.SingleAsync(f => f.WallId == w.WallId && f.Kind == LookOverFindingKind.ScanUnsure);
        Assert.Equal((w.TargetId, (Guid?)extra), (finding.OldHoldId, finding.OtherHoldId));
        Assert.Equal(nameof(NewHoldDiscardReason.InsideCarriedHold), finding.DiscardReason);
    }

    [Fact]
    public async Task OffBoulders_WhenTheOldPhotoLooksDifferent_ItIsDroppedAsToday_AndNothingIsLinked()
    {
        using var h = new WallTestHarness();
        var (w, extra) = await SeedAsync(h, onBoulder: false);
        w.Probe.Set(FitX, TargetY, 0.3);

        var session = await w.Service.ResumeAsync(w.WallId);

        Assert.Equal(NewHoldDiscardReason.InsideCarriedHold, session.SuggestedNewDiscards![extra]);
        Assert.DoesNotContain(session.Carryover, p => p.OldHoldId == w.TargetId);
        Assert.Null(session.ScanProposals);
    }

    [Fact]
    public async Task TwoDetectionsFittingTheKeptHold_AreBothDroppedAsToday_AndNothingIsLinkedOrOffered()
    {
        using var h = new WallTestHarness();
        var (w, extra) = await SeedAsync(h, onBoulder: false);
        var second = await AddDetectionAsync(h, w, 0.585);

        var session = await w.Service.ResumeAsync(w.WallId);

        Assert.Equal(NewHoldDiscardReason.InsideCarriedHold, session.SuggestedNewDiscards![extra]);
        Assert.Equal(NewHoldDiscardReason.InsideCarriedHold, session.SuggestedNewDiscards![second]);
        Assert.DoesNotContain(session.Carryover, p => p.OldHoldId == w.TargetId);
        Assert.Null(session.ScanProposals);
    }

    [Fact]
    public async Task APartOfTheHold_IsDroppedAsToday()
    {
        using var h = new WallTestHarness();
        var (w, extra) = await SeedAsync(h, onBoulder: false, radius: 0.006);

        var session = await w.Service.ResumeAsync(w.WallId);

        Assert.Equal(NewHoldDiscardReason.InsideCarriedHold, session.SuggestedNewDiscards![extra]);
        Assert.DoesNotContain(session.Carryover, p => p.OldHoldId == w.TargetId);
        Assert.Null(session.ScanProposals);
    }

    /// <summary>The look wall with its target not detected again (and larger), both orange, and one detection at the target's spot.</summary>
    private static async Task<(LookWall Wall, Guid Extra)> SeedAsync(WallTestHarness h, bool onBoulder, double radius = 0.05)
    {
        var w = await HoldLookFixture.SeedAsync(h, targetDetected: false);
        await using var db = h.CreateContext();
        var target = await db.Holds.SingleAsync(x => x.Id == w.TargetId);
        (target.FingerprintJson, target.Radius) = (Orange, TargetRadius);
        if (!onBoulder)
        {
            db.BoulderHolds.RemoveRange(await db.BoulderHolds.Where(b => b.HoldId == w.TargetId).ToListAsync());
        }

        await db.SaveChangesAsync();
        return (w, await AddDetectionAsync(h, w, FitX, radius));
    }

    /// <summary>An orange detection at <paramref name="x"/> on the target's row of the staged centre.</summary>
    private static async Task<Guid> AddDetectionAsync(WallTestHarness h, LookWall w, double x, double radius = 0.05)
    {
        await using var db = h.CreateContext();
        var staged = await db.WallPanels.SingleAsync(p => p.WallId == w.WallId && p.Generation == 3 && p.Col == 0);
        var hold = new Hold
        {
            WallId = w.WallId, WallPanelId = staged.Id, X = x, Y = TargetY, Radius = radius, IsAutoDetected = true, Confidence = 0.8,
            NeedsReview = true, Generation = 3, FingerprintJson = Orange,
        };
        db.Holds.Add(hold);
        await db.SaveChangesAsync();
        w.StagedByPanel[staged.Id] = [.. w.StagedByPanel[staged.Id], hold.Id];
        return hold.Id;
    }
}
