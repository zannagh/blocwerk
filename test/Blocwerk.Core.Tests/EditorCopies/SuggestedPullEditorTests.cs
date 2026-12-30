// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared.HoldTools;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// Suggested pull directions in the wall editor: kept, turned or removed there, and neither wiped nor invented by the save of
/// an editor that is behind.
/// </summary>
public sealed class SuggestedPullEditorTests
{
    private static readonly ShapePoint Down = new() { Dx = 0, Dy = 0.05 };

    [Fact]
    public async Task Keep_SetsTheDirection_AndEndsTheSuggestion()
    {
        using var h = new WallTestHarness();
        var hold = await SuggestedAsync(h);

        await EditAsync(h, hold, "KeepPull");

        var stored = await StaleEditor.StoredAsync(h, hold.Id);
        Assert.Equal(0, stored.PullDx);
        Assert.True(stored.PullDy > 0);
        Assert.Null(stored.ProposedPullDx);
    }

    [Fact]
    public async Task Turned_ItIsTheDrawnDirection()
    {
        using var h = new WallTestHarness();
        var hold = await SuggestedAsync(h);

        await EditAsync(h, hold, "SetPullDirection", (1d, 0d));

        var stored = await StaleEditor.StoredAsync(h, hold.Id);
        Assert.True(stored.PullDx > 0);
        Assert.Equal((0, null), (stored.PullDy, stored.ProposedPullDx));
    }

    [Fact]
    public async Task ADirectionSetAgain_IsSent_ThoughThisEditorShowedItAlready()
    {
        using var h = new WallTestHarness();
        var id = (await h.SeedWallAsync(1))[0].Id;
        await EditAsync(h, await StaleEditor.StoredAsync(h, id), "SetPullDirection", (0d, 1d));
        var shown = await StaleEditor.StoredAsync(h, id);
        await ChangeAsync(h, id, x => x.SetPull(new ShapePoint { Dx = 0.03, Dy = 0 }));

        await EditAsync(h, shown, "SetPullDirection", (0d, 1d));

        var stored = await StaleEditor.StoredAsync(h, id);
        Assert.Equal(0, stored.PullDx);
        Assert.True(stored.PullDy > 0);
    }

    [Fact]
    public async Task ASqueezeSetAgain_IsSent_ThoughThisEditorShowedItAlready()
    {
        using var h = new WallTestHarness();
        var id = (await h.SeedWallAsync(1))[0].Id;
        var first = await StaleEditor.StoredAsync(h, id);
        await EditAsync(h, first, "WriteSqueeze", first, 0.05, 0d);
        var shown = await StaleEditor.StoredAsync(h, id);
        await ChangeAsync(h, id, x => x.SetSqueeze(new ShapePoint { Dx = 0, Dy = 0.03 }));

        await EditAsync(h, shown, "WriteSqueeze", shown, 0.05, 0d);

        var stored = await StaleEditor.StoredAsync(h, id);
        Assert.True(stored.SqueezeDx > 0);
        Assert.Equal(0, stored.SqueezeDy);
    }

    [Theory]
    [InlineData("RemoveSuggestedPull")]
    [InlineData("KeepPull", "ClearPull")]
    public async Task Removed_NothingIsLeft(params string[] steps)
    {
        using var h = new WallTestHarness();
        var hold = await SuggestedAsync(h);
        var editor = StaleEditor.Open(h.WallService, [hold]);
        StaleEditor.Pick(editor, hold);

        foreach (var step in steps)
        {
            StaleEditor.Call(editor, step);
        }

        await StaleEditor.Save(editor);

        var stored = await StaleEditor.StoredAsync(h, hold.Id);
        Assert.Equal((null, null), (stored.PullDx, stored.ProposedPullDx));
    }

    [Fact]
    public async Task KeepTheSureOnes_LeavesGuesses_AndDirectionsThatAreSet()
    {
        using var h = new WallTestHarness();
        var seeded = await h.SeedWallAsync(4);
        await ChangeAsync(h, seeded[0].Id, x => x.ProposePull(Down, 9));
        await ChangeAsync(h, seeded[1].Id, x => x.ProposePull(Down, 4));
        await ChangeAsync(h, seeded[2].Id, x => x.ProposePull(Down, 1));
        await ChangeAsync(h, seeded[3].Id, x => x.SetPull(new ShapePoint { Dx = 0.03, Dy = 0 }));
        List<Hold> holds = [];
        foreach (var one in seeded)
        {
            holds.Add(await StaleEditor.StoredAsync(h, one.Id));
        }

        var editor = StaleEditor.Open(h.WallService, holds);
        StaleEditor.Call(editor, "KeepSurePulls");
        await StaleEditor.Save(editor);

        var stored = new List<Hold>();
        foreach (var one in seeded)
        {
            stored.Add(await StaleEditor.StoredAsync(h, one.Id));
        }

        Assert.Equal([true, false, false, true], stored.Select(x => x.GetPull() is not null));
        Assert.Equal([false, true, true, false], stored.Select(x => x.GetProposedPull() is not null));
        Assert.Equal(0.03, stored[3].PullDx);
    }

    [Fact]
    public async Task ASaveFromBeforeTheSuggestion_DoesNotWipeIt()
    {
        using var h = new WallTestHarness();
        var old = (await h.SeedWallAsync(1))[0].Clone();
        await ChangeAsync(h, old.Id, x => x.ProposePull(Down, 7));

        await EditAsync(h, old, "ToggleKickboard", old);

        var stored = await StaleEditor.StoredAsync(h, old.Id);
        Assert.True(stored.IsOnKickboard);
        Assert.Equal((null, 0.05, 7d), (stored.PullDx, stored.ProposedPullDy, stored.ProposedPullCertainty));
    }

    [Fact]
    public async Task ASaveThatStillShowsTheSuggestion_DoesNotBringItBack()
    {
        using var h = new WallTestHarness();
        var old = await SuggestedAsync(h);
        await ChangeAsync(h, old.Id, x => x.DropProposedPull());

        await EditAsync(h, old, "ToggleKickboard", old);

        var stored = await StaleEditor.StoredAsync(h, old.Id);
        Assert.True(stored.IsOnKickboard);
        Assert.Equal((null, null), (stored.PullDx, stored.ProposedPullDx));
    }

    [Theory]
    [InlineData("KeepPull")]
    [InlineData("KeepSurePulls")]
    [InlineData("RemoveSuggestedPull")]
    public async Task WhatSomebodySetMeanwhile_IsNotReplacedByTheGuess(string step)
    {
        using var h = new WallTestHarness();
        var old = await SuggestedAsync(h);
        await ChangeAsync(h, old.Id, x => x.SetPull(new ShapePoint { Dx = 0.03, Dy = 0 }));

        await EditAsync(h, old, step);

        var stored = await StaleEditor.StoredAsync(h, old.Id);
        Assert.Equal((0.03, 0d, null), (stored.PullDx, stored.PullDy, stored.ProposedPullDx));
    }

    [Fact]
    public async Task ASuggestionSomebodyRemovedMeanwhile_IsNotSetByKeep()
    {
        using var h = new WallTestHarness();
        var old = await SuggestedAsync(h);
        await ChangeAsync(h, old.Id, x => x.DropProposedPull());

        await EditAsync(h, old, "KeepPull");

        Assert.Null((await StaleEditor.StoredAsync(h, old.Id)).PullDx);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task KeptAndMarkedChanged_TheGuessIsStored_ButNotOverWhatSomebodySet(bool setMeanwhile, bool markSavedLater)
    {
        using var h = new WallTestHarness();
        var old = await SuggestedAsync(h);
        var editor = StaleEditor.Open(h.WallService, [old]);
        StaleEditor.Pick(editor, old);
        StaleEditor.Call(editor, "KeepPull");
        StaleEditor.Mark(editor, old);
        if (markSavedLater)
        {
            await StaleEditor.Save(editor, marksToo: false);
        }

        if (setMeanwhile)
        {
            await h.WallService.MarkHoldModifiedAsync(old.Id);
            await ChangeAsync(h, old.Id, x => x.SetPull(new ShapePoint { Dx = 0.03, Dy = 0 }));
        }

        await StaleEditor.Save(editor);

        var stored = await StaleEditor.StoredAsync(h, old.Id);
        Assert.True(HoldPullSuggestion.SameWay(stored.GetPull(), setMeanwhile ? new ShapePoint { Dx = 1, Dy = 0 } : Down));
        Assert.True(HoldPullSuggestion.SameWay(stored.GetPull(), editor.Holds.Single().GetPull()));
        Assert.Null(stored.ProposedPullDx);
    }

    private static async Task<Hold> SuggestedAsync(WallTestHarness h)
    {
        var id = (await h.SeedWallAsync(1))[0].Id;
        await ChangeAsync(h, id, x => x.ProposePull(Down, 7));
        return await StaleEditor.StoredAsync(h, id);
    }

    private static async Task ChangeAsync(WallTestHarness h, Guid id, Action<Hold> change)
    {
        await using var db = h.CreateContext();
        change(await db.Holds.SingleAsync(x => x.Id == id));
        await db.SaveChangesAsync();
    }

    private static async Task EditAsync(WallTestHarness h, Hold hold, string step, params object?[] args)
    {
        var editor = StaleEditor.Open(h.WallService, [hold]);
        StaleEditor.Pick(editor, hold);
        StaleEditor.Call(editor, step, args);
        await StaleEditor.Save(editor);
    }
}
