// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallUndo;

/// <summary>Archived boulders, variant families, saves during the undo, leftover records and several 3D models.</summary>
public class WallUndoEdgeTests
{
    [Fact]
    public async Task ABoulderArchivedSince_TakenOutOfTheArchiveAfterTheUndo_IsOnTheCurrentWall()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.H.BoulderService.ArchiveBoulderAsync(s.Frozen);
        await s.UndoAsync();
        await s.H.BoulderService.UnarchiveBoulderAsync(s.Frozen);

        Assert.False((await s.BoulderAsync(s.Frozen)).IsHistoric);
        Assert.Equal([await s.CopyOfAsync(2)], await s.HoldsOfAsync(s.Frozen));
    }

    [Fact]
    public async Task AVariantFamilyTheUpdateMoved_GetsItsParentBack()
    {
        using var s = await UndoScenario.UpdatedAsync(beforeUpdate: x => x.EditAsync(async db =>
            (await db.Boulders.SingleAsync(b => b.Id == x.Plain)).ParentBoulderId = x.Frozen));
        Assert.Equal(s.Plain, (await s.BoulderAsync(s.Frozen)).ParentBoulderId);

        await s.UndoAsync();

        Assert.Null((await s.BoulderAsync(s.Frozen)).ParentBoulderId);
        Assert.Equal(s.Frozen, (await s.BoulderAsync(s.Plain)).ParentBoulderId);
    }

    [Fact]
    public async Task ABoulderSavedWhileTheUndoRuns_StopsTheUndo()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var preview = await s.PreviewAsync();
        var journal = Substitute.For<IChangeJournal>();
        journal.BeginBatch(default!, default, default).ReturnsForAnyArgs(_ =>
        {
            Task.Run(() => s.H.BoulderService.ReviseBoulderAsync(s.Plain, [new(s.TwinId), new(s.NewHoldId)])).GetAwaiter().GetResult();
            return Substitute.For<IDisposable>();
        });

        var ex = await Assert.ThrowsAsync<UserFacingException>(
            () => s.Service(journal: journal).UndoAsync(s.WallId, preview.RecordId, preview.Version));

        Assert.Equal(Core.WallUndo.WallUndoGuard.ChangedMessage, ex.Message);
        Assert.Contains(s.NewHoldId, await s.HoldsOfAsync(s.Plain));
        await using var db = s.H.CreateContext();
        Assert.Null((await db.WallUpdateRecords.SingleAsync()).UndoneAt);
        Assert.Equal(3, (await db.Walls.SingleAsync(w => w.Id == s.WallId)).CurrentGeneration);
    }

    [Fact]
    public async Task ALeftoverRecord_DoesNotBlockTheUpdate()
    {
        using var s = await UndoScenario.UpdatedAsync(beforeUpdate: x => x.EditAsync(db =>
        {
            db.WallUpdateRecords.Add(new WallUpdateRecord { WallId = x.WallId, FromGeneration = 2, ToGeneration = 3 });
            return Task.CompletedTask;
        }));
        Assert.Equal(1, (await s.PreviewAsync()).Panels);
    }

    [Fact]
    public async Task TheModelShownAtTheUpdate_ComesBefore_OneTriedSince()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var atUpdate = Model(s, 30, retiredHoursAgo: 20);
        await s.EditAsync(async db =>
        {
            db.WallGeometryModels.AddRange(atUpdate, Model(s, 60, retiredHoursAgo: 1), Model(s, 0, retiredHoursAgo: null));
            (await db.WallUpdateRecords.SingleAsync()).ModelId = atUpdate.Id;
        });

        await s.UndoAsync();

        await using var db = s.H.CreateContext();
        Assert.Equal(atUpdate.Id, (await db.WallGeometryModels.SingleAsync(m => m.IsActive)).Id);
    }

    private static WallGeometryModel Model(UndoScenario s, int daysAgo, int? retiredHoursAgo) => new()
    {
        WallId = s.WallId, Json = "{}", Source = "test", SchemaVersion = 1, CreatedAt = DateTimeOffset.UtcNow.AddDays(-daysAgo),
        IsActive = retiredHoursAgo is null, RetiredAt = retiredHoursAgo is { } h ? DateTimeOffset.UtcNow.AddHours(-h) : null,
    };
}
