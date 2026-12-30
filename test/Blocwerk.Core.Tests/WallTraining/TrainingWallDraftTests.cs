// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Core.WallTraining.Walls;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What a wall's training photo starts with, and what counts as checked or known to be wrong.</summary>
public sealed class TrainingWallDraftTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task TheDraft_HasTheLiveHolds_WithoutVirtualOnesAndNames()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var named = Auto(0.3, 0.4);
        named.Name = "somebody's favourite";
        var hidden = Auto(0.6, 0.6);
        hidden.IsVirtual = true;
        var made = await s.MadeAsync(named, hidden);

        var hold = Assert.Single(TrainingLabels.Parse((await ProjectAsync(made)).DraftJson).Holds);

        Assert.Equal((named.Id, null, false), (hold.Id, hold.Name, hold.Vouched));
    }

    [Fact]
    public async Task OnlyWhatAPersonAddedOrAnswered_StartsChecked()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var untouched = Auto(0.1, 0.1);
        var (added, carried, kept) = (Auto(0.3, 0.1), Auto(0.5, 0.1), Auto(0.9, 0.1));
        added.IsAutoDetected = carried.IsAutoDetected = kept.IsAutoDetected = false;
        kept.KeptUnconfirmedGeneration = TrainingScenario.Generation;
        var answered = Auto(0.7, 0.1);
        await s.SeedPanelsAsync(untouched, added, carried, answered, kept);
        await using (var db = h.CreateContext())
        {
            db.HoldGenerationLinks.Add(new HoldGenerationLink { WallId = h.WallId, NewHoldId = carried.Id, FromGeneration = 2, ToGeneration = 3 });
            db.WallLookOverFindings.Add(Answered(LookOverFindingKind.UnsureMatch, s.LeftPanel, 0.7, 0.1, answered.Id));
            await db.SaveChangesAsync();
        }

        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);
        Assert.Equal(3, (await s.WallPhotos().OfferAsync(h.WallId))!.Panels[0].ToCheck);
        var made = (await s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation)).Made[0];

        // The detector finds none of them this time: that alone must not make an untouched hold look added by a person.
        await s.DetectAsync(made);

        var holds = (await s.DocumentAsync(made)).Holds;
        Assert.Equal(5, holds.Count);
        Assert.Equal(new[] { added.Id, answered.Id }.Order(), holds.Where(x => x.Checked).Select(x => x.Id).Order());
        Assert.All(holds.Where(x => x.Checked), x => Assert.Equal(BundleCheckedRule.Edited, x.CheckedBy));
    }

    [Fact]
    public async Task TheFreshDetection_IsTheProposal_AndOnlyAnAnsweredNotAHoldIsKnownWrong()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var there = Auto(0.3, 0.4);
        await s.SeedPanelsAsync(there);
        await using (var db = h.CreateContext())
        {
            db.WallLookOverFindings.Add(Answered(LookOverFindingKind.DiscardedDetection, s.LeftPanel, 0.6, 0.3, null));
            await db.SaveChangesAsync();
        }

        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);
        var made = (await s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation)).Made[0];
        await s.DetectAsync(
            made,
            new DetectedHold(0.301, 0.4, 0.05, null, 0.9),
            new DetectedHold(0.6, 0.3, 0.05, null, 0.8),
            new DetectedHold(0.8, 0.8, 0.05, null, 0.7));

        var proposed = TrainingLabels.Parse((await ProjectAsync(made)).ProposalJson).Holds;
        Assert.Equal(3, proposed.Count);
        var document = await s.DocumentAsync(made);
        var hold = Assert.Single(document.Holds);
        Assert.Equal((there.Id, false), (hold.Id, hold.Checked));
        Assert.Equal(proposed.Single(p => p.X < 0.5).Id, Assert.Single(hold.Origins));
        Assert.Equal(proposed.Single(p => p.X is > 0.5 and < 0.7).Id, Assert.Single(document.Rejected).ProposalId);

        // Deleting the hold here says as much as an answer on the wall.
        await s.Drafts().SaveAsync(made, await s.StampAsync(made), new TrainingDraftChanges([], [], [there.Id]));
        Assert.Equal(2, (await s.DocumentAsync(made)).Rejected.Count);
    }

    [Fact]
    public async Task EditingAnUntouchedHoldHere_VouchesForIt()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var hold = Auto(0.3, 0.4);
        var made = await s.MadeAsync(hold);
        await s.DetectAsync(made, new DetectedHold(0.3, 0.4, 0.05, null, 0.9));
        Assert.False(Assert.Single((await s.DocumentAsync(made)).Holds).Checked);

        hold.Color = "red";
        await s.Drafts().SaveAsync(made, await s.StampAsync(made), new TrainingDraftChanges([], [hold], []));

        Assert.True(Assert.Single((await s.DocumentAsync(made)).Holds).Checked);
    }

    private static Hold Auto(double x, double y) => new() { X = x, Y = y, Radius = 0.05, IsAutoDetected = true, Confidence = 0.9 };

    private WallLookOverFinding Answered(LookOverFindingKind kind, Guid panel, double x, double y, Guid? hold) => new()
    {
        WallId = h.WallId,
        Generation = TrainingScenario.Generation,
        Kind = kind,
        PanelId = panel,
        HoldId = hold,
        X = x,
        Y = y,
        Radius = 0.05,
        Status = LookOverFindingStatus.Settled,
        Answer = LookOverAnswer.Settle,
    };

    private async Task<TrainingProject> ProjectAsync(Guid id)
    {
        await using var db = h.CreateContext();
        return await db.TrainingProjects.SingleAsync(p => p.Id == id);
    }
}
