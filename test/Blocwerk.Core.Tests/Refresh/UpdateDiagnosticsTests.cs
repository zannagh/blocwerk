// <copyright file="UpdateDiagnosticsTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldMoves;
using Blocwerk.Core.Refresh.Diagnostics;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// The update diagnostics: per old hold the pairs it was in with their scores and the decision with its reason, per
/// discarded detection the reason; written as one JSON file per run only when the switch is on.
/// </summary>
public sealed class UpdateDiagnosticsTests : IDisposable
{
    private static readonly Guid Linked = Guid.NewGuid();
    private static readonly Guid TakenApart = Guid.NewGuid();
    private static readonly Guid Alone = Guid.NewGuid();
    private static readonly Guid Twin = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();
    private static readonly Guid Dropped = Guid.NewGuid();
    private readonly string folder = Path.Combine(Path.GetTempPath(), "update-diagnostics-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Collect_ListsEveryPairWithItsScores_AndEveryDiscardWithItsReason()
    {
        var d = Collect();

        var linked = d.OldHolds.Single(h => h.OldHoldId == Linked);
        var c = Assert.Single(linked.Candidates);
        Assert.Equal((Twin, 0.93, 4.0, 0.81, "Same", true, false), (c.NewHoldId, c.Confidence, c.ResidualPx, c.LookScore, c.Look, c.Kept, linked.NoTwin));

        var apart = d.OldHolds.Single(h => h.OldHoldId == TakenApart);
        Assert.Equal(("Replaced", false, "Replaced", true), (apart.Candidates[0].Look, apart.Candidates[0].Kept, apart.NotFoundOutcome, apart.NoTwin));

        var alone = d.OldHolds.Single(h => h.OldHoldId == Alone);
        Assert.Equal((0, 0.7, true), (alone.Candidates.Count, alone.SpotScore, alone.NoTwin));

        Assert.Equal([new DiscardDiagnostics(Dropped, "SeenOnNeighbourPanel")], d.Discards);
        Assert.Equal(0.5, d.Thresholds["look.sameLookMinScore"]);
        Assert.Equal(NewHoldTriage.SameAsOldScore, d.Thresholds["triage.sameAsOldScore"]);
    }

    [Fact]
    public void Complete_GivesEachOldHoldItsDecisionAndWhy()
    {
        var d = UpdateDiagnosticsWriter.Complete(Collect(), Decisions());

        var linked = d.OldHolds.Single(h => h.OldHoldId == Linked);
        Assert.Equal(("Carried", (Guid?)Twin), (linked.Decision, linked.DecidedNewHoldId));
        Assert.StartsWith("linked: matcher confidence 0.93, residual 4 px; look Same, score 0.81", linked.Reason);
        Assert.StartsWith("kept in place: the look check took every pair apart", d.OldHolds.Single(h => h.OldHoldId == TakenApart).Reason);
        Assert.EndsWith("boulders marked for review (Replaced)", d.OldHolds.Single(h => h.OldHoldId == TakenApart).Reason);
        Assert.Equal(
            "kept in place: the matcher proposed no detection for it; its spot scored 0.7 (gone below 0.5)",
            d.OldHolds.Single(h => h.OldHoldId == Alone).Reason);
    }

    [Fact]
    public async Task Write_PutsOneFilePerRun_WhenOn()
    {
        var run = Guid.NewGuid();
        var settings = new UpdateDiagnosticsSettings(true, folder);

        var written = await UpdateDiagnosticsWriter.WriteAsync(settings, run, Collect(), Decisions(), NullLogger.Instance, CancellationToken.None);

        Assert.Equal(run, written!.RefreshId);
        using var json = JsonDocument.Parse(await File.ReadAllBytesAsync(settings.FileOf(run)));
        Assert.Equal(run, json.RootElement.GetProperty("refreshId").GetGuid());
        Assert.Equal(3, json.RootElement.GetProperty("oldHolds").GetArrayLength());
        Assert.Equal("SeenOnNeighbourPanel", json.RootElement.GetProperty("discards")[0].GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Write_DoesNothing_WhenOffOrNotCollected()
    {
        var off = new UpdateDiagnosticsSettings(false, folder);

        Assert.Null(await UpdateDiagnosticsWriter.WriteAsync(off, Guid.NewGuid(), Collect(), Decisions(), NullLogger.Instance, CancellationToken.None));
        Assert.Null(await UpdateDiagnosticsWriter.WriteAsync(off with { Enabled = true }, Guid.NewGuid(), null, Decisions(), NullLogger.Instance, CancellationToken.None));
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public async Task Write_NeverThrows_WhenTheFileCannotBeWritten()
    {
        // The folder's place is taken by a file, so the folder cannot be made.
        Directory.CreateDirectory(folder);
        var blocked = Path.Combine(folder, "taken");
        await File.WriteAllTextAsync(blocked, "x");

        var written = await UpdateDiagnosticsWriter.WriteAsync(
            new UpdateDiagnosticsSettings(true, blocked), Guid.NewGuid(), Collect(), Decisions(), NullLogger.Instance, CancellationToken.None);

        Assert.Null(written);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("false", false)]
    [InlineData("yes", false)]
    [InlineData("true", true)]
    [InlineData("True", true)]
    public void Bind_IsOffUnlessTrue(string? value, bool enabled)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [UpdateDiagnosticsSettings.Key] = value })
            .Build();

        var settings = UpdateDiagnosticsSettings.Bind(configuration, null);

        Assert.Equal((enabled, Path.Combine("wall-images", "update-diagnostics")), (settings.Enabled, settings.Folder));
    }

    public void Dispose()
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static UpdateDiagnostics Collect()
    {
        var panel = new LookPanel(Guid.NewGuid(), 0, 0, [], [], [], []);
        var looks = new LookOutcome();
        looks.Pairs.Add(new JudgedPair(new CarryoverProposal(Linked, Twin, 0.93, 4.0), panel, 0.81, 10, 11, true) { Look = HoldLook.Same });
        looks.Pairs.Add(new JudgedPair(new CarryoverProposal(TakenApart, Other, 0.6, 9.0), panel, 0.1, 10, 30, false) { Look = HoldLook.Replaced });
        looks.Spots.Add(new JudgedSpot(Alone, panel, 0.7, 10));
        looks.NotFoundAgain[TakenApart] = HoldMoveOutcome.Replaced;
        var facts = new UpdateDiagnosticsFacts(
            Guid.NewGuid(), 8, AutoMatchStatus.Ok, [], [Hold(Linked), Hold(TakenApart), Hold(Alone)],
            [new CarryoverProposal(Linked, Twin, 0.93, 4.0)], [TakenApart, Alone], looks,
            new Dictionary<Guid, NewHoldDiscardReason> { [Dropped] = NewHoldDiscardReason.SeenOnNeighbourPanel });
        return UpdateDiagnosticsCollector.Collect(facts, new HoldMoveOptions());
    }

    private static List<CarryoverDecision> Decisions() =>
        [new(Linked, CarryKind.Carried, Twin), new(TakenApart, CarryKind.Carried, null), new(Alone, CarryKind.Carried, null)];

    private static Hold Hold(Guid id) => new() { Id = id, Name = "h" };
}
