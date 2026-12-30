// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.LookOver;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Core.WallTraining.Walls;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What a wall's training photo starts with, and what counts as checked or known to be wrong.</summary>
public sealed class TrainingWallDraftTests : IDisposable
{
    private readonly WallTestHarness h = new();
    private int answers;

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

        Assert.Equal((0.3, null, false), (hold.X, hold.Name, hold.Vouched));
    }

    /// <summary>A bundle is a file that leaves this server: no id in it may be found on the wall.</summary>
    [Fact]
    public async Task NoIdOfTheWall_IsInTheDraftOrTheBundle()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (under, on) = (Auto(0.3, 0.4), Auto(0.31, 0.41));
        on.StackedOnHoldId = under.Id;
        await s.SeedPanelsAsync(under, on);
        var spot = Answered(LookOverFindingKind.DiscardedDetection, s.LeftPanel, 0.6, 0.3, null);
        await using (var db = h.CreateContext())
        {
            db.WallLookOverFindings.Add(spot);
            await db.SaveChangesAsync();
        }

        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);
        var made = (await s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation)).Made[0];
        await s.DetectAsync(made, new DetectedHold(0.6, 0.3, 0.05, null, 0.8));

        var draft = (await ProjectAsync(made)).DraftJson!;
        var bundle = System.Text.Json.JsonSerializer.Serialize(await s.DocumentAsync(made));
        Assert.All(
            new[] { under.Id, on.Id, spot.Id, s.LeftPanel, h.WallId },
            id =>
            {
                Assert.DoesNotContain(id.ToString(), draft, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(id.ToString(), bundle, StringComparison.OrdinalIgnoreCase);
            });
        var holds = TrainingLabels.Parse(draft).Holds;
        Assert.Equal(holds.Single(x => x.X < 0.305).Id, holds.Single(x => x.X > 0.305).StackedOnId);
    }

    [Fact]
    public async Task OneTapThatSettlesManyFindings_ChecksNoneOfTheHolds()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var (one, two) = (Auto(0.3, 0.4), Auto(0.7, 0.4));
        await s.SeedPanelsAsync(one, two);
        var findings = new[] { one, two }.Select(x => Answered(LookOverFindingKind.UnsureMatch, s.LeftPanel, x.X, x.Y, x.Id)).ToList();
        await using (var db = h.CreateContext())
        {
            foreach (var finding in findings)
            {
                (finding.Status, finding.Answer, finding.AnsweredAt) = (LookOverFindingStatus.Open, null, null);
                db.WallLookOverFindings.Add(finding);
            }

            await db.SaveChangesAsync();
        }

        var settled = await LookOverFixture.Service(h).SettleAllAsync(
            h.WallId, LookOverFindingKind.UnsureMatch, [.. findings.Select(f => f.Id)], onlyWithoutBoulders: false);
        await using (var db = h.CreateContext())
        {
            // The same tap, after the day from which answers count at all.
            var at = Assert.Single(await db.WallLookOverFindings.Select(f => f.AnsweredAt).Distinct().ToListAsync());
            Assert.NotNull(at);
            await db.WallLookOverFindings.ExecuteUpdateAsync(u => u.SetProperty(f => f.AnsweredAt, TrainingWallHolds.AnswersCountFrom.AddDays(1)));
        }

        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);

        Assert.Equal(2, settled.Settled);
        Assert.Equal(2, (await s.WallPhotos().OfferAsync(h.WallId))!.Panels[0].ToCheck);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(0, 0)]
    public async Task AnAnswerFromBeforeAnswersCount_ChecksNothing(int seconds, int toCheck)
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var hold = Auto(0.3, 0.4);
        await s.SeedPanelsAsync(hold);
        await using (var db = h.CreateContext())
        {
            var finding = Answered(LookOverFindingKind.UnsureMatch, s.LeftPanel, 0.3, 0.4, hold.Id);
            finding.AnsweredAt = TrainingWallHolds.AnswersCountFrom.AddSeconds(seconds);
            db.WallLookOverFindings.Add(finding);
            await db.SaveChangesAsync();
        }

        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);

        Assert.Equal(toCheck, (await s.WallPhotos().OfferAsync(h.WallId))!.Panels[0].ToCheck);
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
        var draft = TrainingLabels.Parse((await ProjectAsync(made)).DraftJson).Holds.ToDictionary(x => x.Id, x => x.X);
        Assert.Equal([0.3, 0.7], holds.Where(x => x.Checked).Select(x => draft[x.Id]).Order());
        Assert.All(holds, x => Assert.Equal([BundleOrigins.FromWall], x.Actions));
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
        Assert.False(hold.Checked);
        Assert.Equal(proposed.Single(p => p.X < 0.5).Id, Assert.Single(hold.Origins));
        Assert.Equal(proposed.Single(p => p.X is > 0.5 and < 0.7).Id, Assert.Single(document.Rejected).ProposalId);

        // Deleting the hold here says as much as an answer on the wall.
        await s.Drafts().SaveAsync(made, await s.StampAsync(made), new TrainingDraftChanges([], [], [hold.Id]));
        Assert.Equal(2, (await s.DocumentAsync(made)).Rejected.Count);
    }

    [Fact]
    public async Task EditingAnUntouchedHoldHere_VouchesForIt()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var hold = Auto(0.3, 0.4);
        var made = await s.MadeAsync(hold);
        await s.DetectAsync(made, new DetectedHold(0.3, 0.4, 0.05, null, 0.9));
        var untouched = Assert.Single((await s.DocumentAsync(made)).Holds);
        Assert.False(untouched.Checked);

        (hold.Id, hold.Color) = (untouched.Id, "red");
        await s.Drafts().SaveAsync(made, await s.StampAsync(made), new TrainingDraftChanges([], [hold], []));

        var edited = Assert.Single((await s.DocumentAsync(made)).Holds);
        Assert.True(edited.Checked);
        Assert.Equal([BundleOrigins.Relabelled], edited.Actions);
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
        AnsweredAt = TrainingWallHolds.AnswersCountFrom.AddMinutes(++answers),
    };

    private async Task<TrainingProject> ProjectAsync(Guid id)
    {
        await using var db = h.CreateContext();
        return await db.TrainingProjects.SingleAsync(p => p.Id == id);
    }
}
