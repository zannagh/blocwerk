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
/// The wall editor's Save of holds that are also marked changed: the pull and squeeze set here survive the mark, those
/// from before do not come back, and the editor's copy shows the same.
/// </summary>
public sealed class HoldBatchMarkedValuesTests : IDisposable
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private readonly WallTestHarness harness = new();
    private readonly List<HoldBatchOutcome> outcomes = [];
    private IWallService walls = null!;
    private bool addFails;

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task WhatWasSetHere_SurvivesTheMark_AndWhatWasThereBeforeDoesNot()
    {
        var (editor, hold) = await SeedAsync();
        Change(editor, hold, h => h.SetPull(new() { Dx = -0.1, Dy = 0.05 }));
        Mark(editor, hold);

        await SaveAsync(editor);

        await AssertStoredAndShownAsync(hold, (-0.1, null));
    }

    [Fact]
    public async Task AClearedValue_StaysCleared()
    {
        var (editor, hold) = await SeedAsync();
        Change(editor, hold, h => h.SetPull(null));
        Mark(editor, hold);

        await SaveAsync(editor);

        await AssertStoredAndShownAsync(hold, (null, null));
    }

    [Fact]
    public async Task AHoldOnlyMarked_ForgetsBoth_AlsoInTheEditor()
    {
        var (editor, hold) = await SeedAsync();
        Mark(editor, hold);

        await SaveAsync(editor);

        await AssertStoredAndShownAsync(hold, (null, null));
    }

    [Fact]
    public async Task ASecondMark_KeepsWhatWasSetSinceTheFirst_AlsoThroughTheNextChange()
    {
        var (editor, hold) = await SeedAsync();
        Mark(editor, hold);
        await SaveAsync(editor);
        Change(editor, hold, h => h.SetPull(new() { Dx = -0.1, Dy = 0.05 }));
        await SaveAsync(editor);

        Mark(editor, hold);
        await SaveAsync(editor);
        await AssertStoredAndShownAsync(hold, (-0.1, null));

        // The hold is sent whole: what the editor lost would be lost on the server now.
        Change(editor, hold, h => h.X += 0.01);
        await SaveAsync(editor);

        await AssertStoredAndShownAsync(hold, (-0.1, null));
    }

    [Fact]
    public async Task ASecondMark_WithASqueezeSetInTheSameSave_KeepsThePullToo()
    {
        var (editor, hold) = await SeedAsync();
        Mark(editor, hold);
        await SaveAsync(editor);
        Change(editor, hold, h => h.SetPull(new() { Dx = -0.1, Dy = 0.05 }));
        await SaveAsync(editor);

        Change(editor, hold, h => h.SetSqueeze(new() { Dx = 0.2, Dy = 0 }));
        Mark(editor, hold);
        await SaveAsync(editor);

        await AssertStoredAndShownAsync(hold, (-0.1, 0.2));
    }

    [Fact]
    public async Task AHoldWhoseSaveFailed_GetsNothingAfterTheMark_AndKeepsItForTheNextSave()
    {
        var (editor, hold) = await SeedAsync();
        Change(editor, hold, h =>
        {
            h.Name = new string('n', Hold.MaxNameLength + 1);
            h.SetPull(new() { Dx = -0.1, Dy = 0.05 });
        });
        Mark(editor, hold);

        await SaveAsync(editor);

        Assert.Null((await StoredAsync(hold.Id)).PullDx);
        Assert.Equal((-0.1, (double?)null), (hold.PullDx, hold.SqueezeDx));
        Assert.Contains(hold.Id, Ids(editor, "_updatedHoldIds"));

        hold.Name = "Short";
        await SaveAsync(editor);

        await AssertStoredAndShownAsync(hold, (-0.1, null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewHoldMarked_IsMarkedUnderItsSavedId_AndKeepsAllItHas(bool markFails)
    {
        var (editor, _) = await SeedAsync();
        if (markFails)
        {
            walls = FailingCallProxy<IWallService>.Wrap(walls, nameof(IWallService.MarkHoldModifiedAsync), 1, new TimeoutException());
        }

        var fresh = new Hold { WallId = harness.WallId, X = 0.6, Y = 0.6, Radius = 0.02 };
        fresh.SetPull(new() { Dx = -0.1, Dy = 0.05 });
        Snapshot(editor);
        editor.Holds.Add(fresh);
        ((List<Hold>)Field(editor, "_addedHolds")).Add(fresh);
        Mark(editor, fresh);

        await SaveAsync(editor);
        if (markFails)
        {
            Assert.Equal([fresh.Id], Ids(editor, "_markChangedHoldIds"));
            await SaveAsync(editor);
        }

        Assert.Empty(outcomes.SelectMany(o => o.Gone));
        Assert.Empty(Ids(editor, "_markChangedHoldIds"));
        Assert.Equal(-0.1, (await StoredAsync(fresh.Id)).PullDx);
    }

    [Fact]
    public async Task ANewHoldThatWasNotAdded_KeepsItsMark()
    {
        var (editor, _) = await SeedAsync();
        addFails = true;
        var fresh = new Hold { WallId = harness.WallId, X = 0.6, Y = 0.6, Radius = 0.02 };
        Snapshot(editor);
        editor.Holds.Add(fresh);
        ((List<Hold>)Field(editor, "_addedHolds")).Add(fresh);
        Mark(editor, fresh);

        await SaveAsync(editor);

        Assert.Empty(outcomes[^1].Gone);
        Assert.Equal([fresh.Id], Ids(editor, "_markChangedHoldIds"));
    }

    [Fact]
    public async Task AFailedWriteAfterTheMark_StaysToBeSaved()
    {
        var (editor, hold) = await SeedAsync();
        walls = FailingCallProxy<IWallService>.Wrap(walls, nameof(IWallService.UpdateHoldAsync), 2, new TimeoutException());
        Change(editor, hold, h => h.SetPull(new() { Dx = -0.1, Dy = 0.05 }));
        Mark(editor, hold);

        await SaveAsync(editor);

        Assert.Equal([hold.Id], outcomes[^1].NotUpdated);
        Assert.Contains(hold.Id, Ids(editor, "_updatedHoldIds"));
        Assert.Empty(Ids(editor, "_markChangedHoldIds"));

        await SaveAsync(editor);

        await AssertStoredAndShownAsync(hold, (-0.1, null));
    }

    [Fact]
    public async Task ANewHoldWhoseWriteAfterTheMarkFailed_IsDiscardedToWhatIsStored()
    {
        var (editor, _) = await SeedAsync();
        walls = FailingCallProxy<IWallService>.Wrap(walls, nameof(IWallService.UpdateHoldAsync), 1, new TimeoutException());
        var fresh = new Hold { WallId = harness.WallId, X = 0.6, Y = 0.6, Radius = 0.02 };
        fresh.SetPull(new() { Dx = -0.1, Dy = 0.05 });
        Snapshot(editor);
        editor.Holds.Add(fresh);
        ((List<Hold>)Field(editor, "_addedHolds")).Add(fresh);
        Mark(editor, fresh);

        await SaveAsync(editor);
        Assert.Equal([fresh.Id], outcomes[^1].NotUpdated);
        Assert.Equal(-0.1, fresh.PullDx);
        typeof(WallPhotoEditor).GetMethod("DiscardChanges", Private)!.Invoke(editor, []);

        Assert.Null((await StoredAsync(fresh.Id)).PullDx);
        Assert.Null(editor.Holds.Single(h => h.Id == fresh.Id).PullDx);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMarkStillPendingAfterTheHoldWasSaved_KeepsWhatWasSet(bool markFails)
    {
        var (editor, hold) = await SeedAsync();
        if (markFails)
        {
            walls = FailingCallProxy<IWallService>.Wrap(walls, nameof(IWallService.MarkHoldModifiedAsync), 1, new TimeoutException());
        }

        Change(editor, hold, h => h.SetPull(new() { Dx = -0.1, Dy = 0.05 }));
        Mark(editor, hold);

        // Without the destructive part (the save before a deployment) the mark is left pending.
        await SaveAsync(editor, includeDestructive: markFails);
        Assert.Equal([hold.Id], Ids(editor, "_markChangedHoldIds"));
        await SaveAsync(editor);

        Assert.Equal(-0.1, (await StoredAsync(hold.Id)).PullDx);
    }

    [Fact]
    public async Task ProductSetNameAndMount_SetInTheSaveThatMarks_SurviveTheMark()
    {
        var (editor, hold) = await SeedAsync();
        var product = await HoldProductServiceTests.Service(harness).EnsureAsync(harness.WallId, "Euro Holds", "Crimp");
        var member = new HoldSetMember(Guid.NewGuid(), "A");
        await using (var db = harness.CreateContext())
        {
            (await db.HoldProducts.SingleAsync()).SetMembers = [member];
            await db.SaveChangesAsync();
        }

        Change(editor, hold, h => (h.HoldProductId, h.SetMemberId, h.Mount) = (product.Id, member.Id, HoldMounts.Bolt));
        Mark(editor, hold);

        await SaveAsync(editor);

        var stored = await StoredAsync(hold.Id);
        Assert.Equal((product.Id, member.Id, HoldMounts.Bolt), (stored.HoldProductId, stored.SetMemberId, stored.Mount));
        Assert.Equal((member.Id, HoldMounts.Bolt), (hold.SetMemberId, hold.Mount));
    }

    [Fact]
    public async Task AnotherHoldOfTheSameSet_PickedOnAMarkedHold_KeepsProductNameAndMount()
    {
        var (editor, hold) = await SeedAsync();
        var product = await HoldProductServiceTests.Service(harness).EnsureAsync(harness.WallId, "Euro Holds", "Crimp");
        var (first, second) = (new HoldSetMember(Guid.NewGuid(), "A"), new HoldSetMember(Guid.NewGuid(), "B"));
        await using (var db = harness.CreateContext())
        {
            (await db.HoldProducts.SingleAsync()).SetMembers = [first, second];
            await db.SaveChangesAsync();
        }

        Change(editor, hold, h => (h.HoldProductId, h.SetMemberId, h.Mount) = (product.Id, first.Id, HoldMounts.Bolt));
        await SaveAsync(editor);
        Change(editor, hold, h => h.SetMemberId = second.Id);
        Mark(editor, hold);

        await SaveAsync(editor);

        var stored = await StoredAsync(hold.Id);
        Assert.Equal((product.Id, second.Id, HoldMounts.Bolt), (stored.HoldProductId, stored.SetMemberId, stored.Mount));
    }

    private async Task<(WallPhotoEditor Editor, Hold Hold)> SeedAsync()
    {
        var holds = await harness.SeedWallAsync(2);
        walls = harness.WallService;
        await using (var db = harness.CreateContext())
        {
            var stored = await db.Holds.FindAsync(holds[0].Id);
            (stored!.PullDx, stored.PullDy, stored.SqueezeDx, stored.SqueezeDy) = (0.1, 0.2, 0.3, 0.4);
            await db.SaveChangesAsync();
        }

        var shown = holds.Select(h => h.Clone()).ToList();
        (shown[0].PullDx, shown[0].PullDy, shown[0].SqueezeDx, shown[0].SqueezeDy) = (0.1, 0.2, 0.3, 0.4);

        // Set directly because there is no renderer here to pass parameters (BL0005 is about real renders).
#pragma warning disable BL0005
        var editor = new WallPhotoEditor
        {
            Holds = shown,
            OnBatchSave = new EventCallback<WallPhotoEditor.BatchChanges>(null, async (WallPhotoEditor.BatchChanges changes) =>
                outcomes.Add(await new HoldBatchSaver(walls, AddAsync, NullLogger.Instance).SaveAsync(changes))),
        };
#pragma warning restore BL0005
        return (editor, shown[0]);
    }

    private async Task<Guid> AddAsync(Hold h) =>
        addFails ? throw new TimeoutException() : (await harness.WallService.AddHoldAsync(harness.WallId, h.X, h.Y, h.Radius, h.Color, pull: h.GetPull(), squeeze: h.GetSqueeze())).Id;

    private static object Field(WallPhotoEditor editor, string name) => typeof(WallPhotoEditor).GetField(name, Private)!.GetValue(editor)!;

    private static HashSet<Guid> Ids(WallPhotoEditor editor, string name) => (HashSet<Guid>)Field(editor, name);

    private static void Snapshot(WallPhotoEditor editor) => typeof(WallPhotoEditor).GetMethod("EnsureSnapshot", Private)!.Invoke(editor, []);

    private static void Change(WallPhotoEditor editor, Hold hold, Action<Hold> change)
    {
        Snapshot(editor);
        change(hold);
        Ids(editor, "_updatedHoldIds").Add(hold.Id);
    }

    private static void Mark(WallPhotoEditor editor, Hold hold) => Ids(editor, "_markChangedHoldIds").Add(hold.Id);

    private static Task SaveAsync(WallPhotoEditor editor, bool includeDestructive = true) =>
        (Task<bool>)typeof(WallPhotoEditor).GetMethod("SaveBatchAsync", Private)!.Invoke(editor, [includeDestructive])!;

    private async Task<Hold> StoredAsync(Guid id)
    {
        await using var db = harness.CreateContext();
        return await db.Holds.AsNoTracking().SingleAsync(h => h.Id == id);
    }

    private async Task AssertStoredAndShownAsync(Hold shown, (double? Pull, double? Squeeze) expected)
    {
        var stored = await StoredAsync(shown.Id);
        Assert.True(stored.NeedsReview);
        Assert.Equal(expected, (stored.PullDx, stored.SqueezeDx));
        Assert.Equal(expected, (shown.PullDx, shown.SqueezeDx));
    }
}
