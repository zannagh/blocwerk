// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Automation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A hold save that loses a race is rebased and saved again; the change journal must record it once, with the winner's
/// values as "before", so reverting it brings back the winner's edit rather than wiping it.
/// </summary>
public sealed class HoldRaceJournalTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALostRace_IsJournalledOnce_FromTheWinnersState_AndItsRevertKeepsTheWinnersEdit(bool inABatch)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var h = f.Harness;
        var journal = AutomationApiFixture.Journal(h);
        var factory = new HoldRaceContextFactory(new JournalledDbContextFactory(h, journal), () => WinnerAsync(f));
        var service = new WallService(
            factory, h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance, changeJournal: inABatch ? journal : null);

        await service.UpdateHoldAsync(f.Centre.Id, new HoldEdit { X = 0, Y = 0, Radius = 0, KeepGeometry = true, Color = "blue" });

        await using var db = h.CreateContext();
        var key = f.Centre.Id.ToString();
        var entry = Assert.Single(await db.ChangeJournalEntries.Where(e => e.EntityType == nameof(Hold) && e.KeyJson.Contains(key)).ToListAsync());
        Assert.Single(await db.ChangeJournalBatches.ToListAsync());
        Assert.Equal("green", JsonDocument.Parse(entry.BeforeJson!).RootElement.GetProperty(nameof(Hold.Color)).GetString());

        var reverted = await new ChangeJournalReverter(new JournalledDbContextFactory(h, journal), journal).RevertBatchAsync(entry.BatchId);

        Assert.True(reverted.Reverted);
        var hold = await f.LoadHoldAsync(f.Centre.Id);
        Assert.Equal(("green", "Crimp"), (hold.Color, hold.Name));
    }

    [Fact]
    public async Task AnAdHocSave_ThatLosesTwoAttempts_IsJournalledOnce_FromTheLastWinner()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var service = AdHocService(f, times: 2, out var colours);
        var h = f.Harness;

        await service.UpdateHoldAsync(f.Centre.Id, new HoldEdit { X = 0, Y = 0, Radius = 0, KeepGeometry = true, Color = "blue" });

        await using var db = h.CreateContext();
        var batch = Assert.Single(await db.ChangeJournalBatches.ToListAsync());
        Assert.Equal("adhoc", batch.Label);
        var entry = Assert.Single(await db.ChangeJournalEntries.Where(e => e.EntityType == nameof(Hold)).ToListAsync());
        Assert.Equal(colours[^1], JsonDocument.Parse(entry.BeforeJson!).RootElement.GetProperty(nameof(Hold.Color)).GetString());
        Assert.Equal("blue", (await f.LoadHoldAsync(f.Centre.Id)).Color);
    }

    [Fact]
    public async Task ASave_ThatLosesEveryAttempt_Fails_AndLeavesNoJournalBehind()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var service = AdHocService(f, times: 3, out var colours);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            service.UpdateHoldAsync(f.Centre.Id, new HoldEdit { X = 0, Y = 0, Radius = 0, KeepGeometry = true, Color = "blue" }));

        await using var db = f.Harness.CreateContext();
        Assert.Empty(await db.ChangeJournalBatches.ToListAsync());
        Assert.Empty(await db.ChangeJournalEntries.ToListAsync());
        Assert.Equal(3, colours.Count);
        Assert.Equal(colours[^1], (await f.LoadHoldAsync(f.Centre.Id)).Color);
    }

    /// <summary>A journalled service without a batch (each save its own ad-hoc batch) whose first saves lose a race.</summary>
    private static WallService AdHocService(PanelCropFixture f, int times, out List<string> colours)
    {
        var h = f.Harness;
        var written = new List<string>();
        colours = written;
        var factory = new HoldRaceContextFactory(
            new JournalledDbContextFactory(h, AutomationApiFixture.Journal(h)),
            async () =>
            {
                written.Add($"green-{written.Count}");
                await using var db = h.CreateContext();
                (await db.Holds.SingleAsync(x => x.Id == f.Centre.Id)).Color = written[^1];
                await db.SaveChangesAsync();
            },
            times);
        return new WallService(factory, h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance);
    }

    /// <summary>The other edit, saved outside the journal while the journalled save is on its way.</summary>
    private static async Task WinnerAsync(PanelCropFixture f)
    {
        await using var db = f.Harness.CreateContext();
        var hold = await db.Holds.SingleAsync(x => x.Id == f.Centre.Id);
        (hold.Color, hold.Name) = ("green", "Crimp");
        await db.SaveChangesAsync();
    }
}
