// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The wall editor's Save on a real wall whose holds somebody else removes meanwhile, or of which one cannot be saved:
/// everything else is saved, and what is not stays in the editor.
/// </summary>
public class HoldBatchSaverTests
{
    private static readonly MethodInfo SaveBatch =
        typeof(WallPhotoEditor).GetMethod("SaveBatchAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;

    [Fact]
    public async Task HoldsSomebodyElseRemoved_AreLeftOut_AndTheRestIsSaved()
    {
        using var harness = new WallTestHarness();
        var holds = await harness.SeedWallAsync(5);
        foreach (var hold in holds.Take(3))
        {
            await harness.WallService.DeleteHoldAsync(hold.Id);
        }

        holds[0].Name = "Big one";
        holds[3].X = 0.77;
        var fresh = new Hold { WallId = harness.WallId, X = 0.6, Y = 0.6, Radius = 0.02 };
        var outcome = await Saver(harness).SaveAsync(new([fresh], [holds[0], holds[3]], [holds[2].Id, holds[4].Id], [holds[0].Id, holds[1].Id]));

        Assert.Equal(holds.Take(3).Select(h => h.Id).ToHashSet(), outcome.Gone);
        Assert.Equal((0, 3), (outcome.Left, outcome.Saved));
        Assert.Equal(
            "Saved 3 changes. Big one and 2 holds without a name were removed by someone else meanwhile, so your changes to them are gone.",
            HoldBatchNotice.Text(outcome, new Dictionary<Guid, string> { [holds[0].Id] = "Big one" }));

        await using var db = harness.DbContextFactory.CreateDbContext();
        db.CurrentUserId = harness.Owner.Id;
        var stored = await db.Holds.Where(h => h.WallId == harness.WallId).ToDictionaryAsync(h => h.Id);
        Assert.Equal(new HashSet<Guid> { holds[3].Id, fresh.Id }, stored.Keys.ToHashSet());
        Assert.Equal(0.77, stored[holds[3].Id].X);
    }

    [Fact]
    public async Task AHoldOnlyDeletedByBoth_IsNoLostChange()
    {
        using var harness = new WallTestHarness();
        var holds = await harness.SeedWallAsync(1);
        await harness.WallService.DeleteHoldAsync(holds[0].Id);

        var outcome = await Saver(harness).SaveAsync(new([], [], [holds[0].Id], []));

        Assert.Equal("1 hold without a name was removed by someone else meanwhile.", HoldBatchNotice.Text(outcome, new Dictionary<Guid, string>()));
    }

    [Fact]
    public async Task AHoldThatCannotBeSaved_StaysInTheEditor_AndTheRestIsSaved()
    {
        using var harness = new WallTestHarness();
        var holds = (await harness.SeedWallAsync(3)).Select(h => h.Clone()).ToList();
        await harness.WallService.DeleteHoldAsync(holds[2].Id);
        HoldBatchOutcome? outcome = null;
        var editor = Editor(holds, async changes =>
        {
            outcome = await Saver(harness).SaveAsync(changes);
        });
        var before = holds.Select(h => h.Clone()).ToList();
        typeof(WallPhotoEditor).GetField("_snapshotHolds", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(editor, before);
        holds[0].Name = new string('n', Hold.MaxNameLength + 1);
        holds[1].X = 0.77;
        holds[2].X = 0.77;
        Pending(editor).UnionWith(holds.Select(h => h.Id));

        await (Task<bool>)SaveBatch.Invoke(editor, [true])!;

        Assert.Equal([holds[0].Id], Pending(editor));
        Assert.Equal(
            "Saved 1 changes. 1 hold without a name was removed by someone else meanwhile, so your change to it is gone. "
            + "1 change could not be saved and is still here. " + HoldNameTooLongException.Refusal,
            HoldBatchNotice.Text(outcome!, new Dictionary<Guid, string>()));

        // The page shows what is stored, with the name that is still to be saved; Discard drops that name only.
        await using var db = harness.DbContextFactory.CreateDbContext();
        db.CurrentUserId = harness.Owner.Id;
        var stored = await db.Holds.AsNoTracking().Where(h => h.WallId == harness.WallId).ToListAsync();
        var merged = outcome!.Merge(holds, stored);
        Assert.Equal([holds[0].Name, null], merged.OrderBy(h => h.X).Select(h => h.Name));
        var snapshot = (List<Hold>)typeof(WallPhotoEditor).GetField("_snapshotHolds", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(editor)!;
        Assert.Null(snapshot.Single(h => h.Id == holds[0].Id).Name);
        Assert.Equal(0.77, snapshot.Single(h => h.Id == holds[1].Id).X);
    }

    [Fact]
    public async Task AFailureNobodyExpects_EndsNothing_AndKeepsEveryKindOfChange()
    {
        using var harness = new WallTestHarness();
        var holds = await harness.SeedWallAsync(1);
        var fresh = new Hold { WallId = harness.WallId, X = 0.6, Y = 0.6, Radius = 0.02 };
        holds[0].StackedOnHoldId = fresh.Id;
        var saver = new HoldBatchSaver(harness.WallService, _ => throw new TimeoutException("The database is away."), NullLogger.Instance);

        var outcome = await saver.SaveAsync(new([fresh], holds, [], []) { Restacked = new HashSet<Guid> { holds[0].Id } });

        Assert.Equal([fresh.Id], outcome.NotAdded);
        Assert.Equal([holds[0].Id], outcome.NotUpdated);
        Assert.Equal(fresh.Id, outcome.Merge([holds[0], fresh], [holds[0].Clone()])[0].StackedOnHoldId);
        Assert.DoesNotContain("database", HoldBatchNotice.Text(outcome, new Dictionary<Guid, string>()));
    }

    [Fact]
    public async Task HoldsChangedBeforeTheirTurn_AreSavedAsTheyWereSent()
    {
        using var harness = new WallTestHarness();
        var holds = (await harness.SeedWallAsync(2)).Select(h => h.Clone()).ToList();
        holds[0].X = 0.77;
        Hold[] fresh = [New(0.6, holds[0].Id), New(0.7, null)];
        var saver = new HoldBatchSaver(
            harness.WallService,
            async h =>
            {
                // The first is being saved: the user goes on with all of them.
                (fresh[0].StackedOnHoldId, fresh[1].X, holds[0].X) = (holds[1].Id, 0.9, 0.9);
                return (await harness.WallService.AddHoldAsync(harness.WallId, h.X, h.Y, h.Radius, h.Color)).Id;
            },
            NullLogger.Instance);

        var outcome = await saver.SaveAsync(new([.. fresh], [holds[0]], [], []) { Restacked = new HashSet<Guid> { fresh[0].Id } });

        Assert.True(outcome.Complete);
        await using var db = harness.DbContextFactory.CreateDbContext();
        db.CurrentUserId = harness.Owner.Id;
        var stored = await db.Holds.Where(h => h.WallId == harness.WallId).ToDictionaryAsync(h => h.Id);
        Assert.Equal((0.77, 0.7), (stored[holds[0].Id].X, stored[fresh[1].Id].X));
        Assert.Equal(holds[0].Id, stored[fresh[0].Id].StackedOnHoldId);
        Assert.Equal((0.9, 0.9), (holds[0].X, fresh[1].X));      // the editor's own stay as the user left them

        Hold New(double x, Guid? on) => new() { Id = Guid.NewGuid(), WallId = harness.WallId, X = x, Y = 0.6, Radius = 0.02, StackedOnHoldId = on };
    }

    [Theory]
    [InlineData("update")]
    [InlineData("mark")]
    [InlineData("delete")]
    public async Task AHoldThatIsNotThere_IsAFailureOfItsOwnType(string what)
    {
        using var harness = new WallTestHarness();
        await harness.SeedWallAsync(1);
        var id = Guid.NewGuid();
        var gone = await Assert.ThrowsAsync<HoldGoneException>(() => what switch
        {
            "update" => harness.WallService.UpdateHoldAsync(id, new HoldEdit { X = 0.1, Y = 0.1, Radius = 0.02 }),
            "mark" => harness.WallService.MarkHoldModifiedAsync(id),
            _ => harness.WallService.DeleteHoldAsync(id),
        });

        Assert.Equal(id, gone.HoldId);
    }

    private static HoldBatchSaver Saver(WallTestHarness harness) => new(
        harness.WallService,
        async h => (await harness.WallService.AddHoldAsync(harness.WallId, h.X, h.Y, h.Radius, h.Color)).Id,
        NullLogger.Instance);

    private static WallPhotoEditor Editor(List<Hold> holds, Func<WallPhotoEditor.BatchChanges, Task> onSave)
    {
        // Set directly because there is no renderer here to pass parameters (BL0005 is about real renders).
#pragma warning disable BL0005
        return new WallPhotoEditor { Holds = holds, OnBatchSave = new EventCallback<WallPhotoEditor.BatchChanges>(null, onSave) };
#pragma warning restore BL0005
    }

    private static HashSet<Guid> Pending(WallPhotoEditor editor) =>
        (HashSet<Guid>)typeof(WallPhotoEditor).GetField("_updatedHoldIds", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(editor)!;
}
