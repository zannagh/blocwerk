// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallUndo;

/// <summary>
/// After an undo the wall never shows the 3D model of the undone version. The 3D view and the magnifier both read the
/// wall's active model, so that is what these check.
/// </summary>
public class WallUndoModelTests
{
    [Fact]
    public async Task AModelFromLongBefore_Stays_AndTheHoldsKeepTheirPlace()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var model = await AddModelAsync(s, daysAgo: 30, active: true);
        await PlacedOnAsync(s, model);

        Assert.Equal(WallUndoModelKind.Unchanged, (await s.UndoAsync()).Model);

        Assert.Equal(model, await ActiveAsync(s));
        Assert.Equal("f1", await FacetOfCopyAsync(s));
    }

    [Fact]
    public async Task TheUndoneVersionsModel_GivesWayToTheEarlierOne()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var earlier = await AddModelAsync(s, daysAgo: 30, active: false, retired: true);
        var undone = await AddModelAsync(s, daysAgo: 0, active: true);
        await PlacedOnAsync(s, earlier);

        Assert.Equal(WallUndoModelKind.Earlier, (await s.UndoAsync()).Model);

        Assert.Equal(earlier, await ActiveAsync(s));
        Assert.Equal("f1", await FacetOfCopyAsync(s));
        await using var db = s.H.CreateContext();
        Assert.NotNull((await db.WallGeometryModels.SingleAsync(m => m.Id == undone)).RetiredAt);
    }

    [Fact]
    public async Task NoEarlierModel_HidesIt_InThe3DViewToo()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var undone = await AddModelAsync(s, daysAgo: 0, active: true);

        Assert.Equal(WallUndoModelKind.Hidden, (await s.UndoAsync()).Model);

        Assert.Null(await ActiveAsync(s));
        await using var db = s.H.CreateContext();
        Assert.True(await db.WallGeometryModels.AnyAsync(m => m.Id == undone));
        Assert.Empty(await db.WallGeometryTextures.Where(t => t.GeometryModel.WallId == s.WallId && t.GeometryModel.IsActive).ToListAsync());
    }

    [Fact]
    public async Task AnEarlierModelWithoutFiles_IsNotShown()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await AddModelAsync(s, daysAgo: 30, active: false, retired: true, filesGone: true);
        await AddModelAsync(s, daysAgo: 0, active: true);
        Assert.Equal(WallUndoModelKind.Hidden, (await s.UndoAsync()).Model);
    }

    [Fact]
    public async Task AModelOfTheSameVisit_CountsAsTheUndoneVersions()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await AddModelAsync(s, daysAgo: 0.5, active: true);
        Assert.Equal(WallUndoModelKind.Hidden, (await s.PreviewAsync()).Model);
    }

    [Fact]
    public async Task TheModelAScanUpdateWasProcessedWith_Stays_HoweverRecentItIs()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await AddModelAsync(s, daysAgo: 30, active: false, retired: true);
        var scanned = await AddModelAsync(s, daysAgo: 0.5, active: true);
        await s.EditAsync(async db =>
        {
            var session = new WallUpdateSession { WallId = s.WallId, CreatedByUserId = s.H.Owner.Id, ScanModelId = scanned, Status = WallUpdateSessionStatus.Promoted };
            db.WallUpdateSessions.Add(session);
            (await db.WallUpdateRecords.SingleAsync()).SessionId = session.Id;
        });

        Assert.Equal(WallUndoModelKind.Unchanged, (await s.UndoAsync()).Model);
        Assert.Equal(scanned, await ActiveAsync(s));
    }

    [Fact]
    public async Task ACorrectionMadeSince_OfAnOldModel_IsStillTheOldWall()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var root = await AddModelAsync(s, daysAgo: 30, active: false, retired: true);
        var correction = await AddModelAsync(s, daysAgo: 0, active: true, from: root);

        Assert.Equal(WallUndoModelKind.Unchanged, (await s.UndoAsync()).Model);
        Assert.Equal(correction, await ActiveAsync(s));

        // Placed on the model before the correction: no place is better than a wrong one.
        Assert.Null(await FacetOfCopyAsync(s));
    }

    [Fact]
    public async Task AModelSolvedSinceFromOldPhotos_IsStillTheOldWall()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var model = await AddModelAsync(s, daysAgo: 0, active: true);
        await s.EditAsync(db =>
        {
            db.WallCaptures.Add(new WallCapture
            {
                WallId = s.WallId, CreatedByUserId = s.H.Owner.Id, Status = WallCaptureStatus.Succeeded, GeometryModelId = model,
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-20),
            });
            return Task.CompletedTask;
        });
        Assert.Equal(WallUndoModelKind.Unchanged, (await s.PreviewAsync()).Model);
    }

    [Fact]
    public async Task ThePanelThatComesBack_KeepsItsDate_SoTheMagnifierAcceptsTheEarlierModel()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.UndoAsync();
        await using var db = s.H.CreateContext();
        var old = await db.WallPanels.SingleAsync(p => p.Id == s.CentreId);
        Assert.Equal(old.CreatedAt, (await db.WallPanels.SingleAsync(p => p.Generation == 4)).CreatedAt);
    }

    private static async Task<Guid> AddModelAsync(
        UndoScenario s, double daysAgo, bool active, bool retired = false, bool filesGone = false, Guid? from = null)
    {
        var at = DateTimeOffset.UtcNow.AddDays(-daysAgo);
        var model = new WallGeometryModel
        {
            WallId = s.WallId, Json = "{}", Source = "test", SchemaVersion = 1, CreatedAt = at, IsActive = active, DerivedFromModelId = from,
            RetiredAt = retired ? DateTimeOffset.UtcNow : null, FilesRemovedAt = filesGone ? DateTimeOffset.UtcNow : null,
        };
        await s.EditAsync(db =>
        {
            db.WallGeometryModels.Add(model);
            return Task.CompletedTask;
        });
        return model.Id;
    }

    private static Task PlacedOnAsync(UndoScenario s, Guid model) =>
        s.EditAsync(async db => (await db.WallUpdateRecords.SingleAsync()).ModelId = model);

    private static async Task<Guid?> ActiveAsync(UndoScenario s)
    {
        await using var db = s.H.CreateContext();
        return await db.WallGeometryModels.Where(m => m.WallId == s.WallId && m.IsActive).Select(m => (Guid?)m.Id).SingleOrDefaultAsync();
    }

    private static async Task<string?> FacetOfCopyAsync(UndoScenario s)
    {
        var id = await s.CopyOfAsync(0);
        await using var db = s.H.CreateContext();
        return (await db.Holds.SingleAsync(h => h.Id == id)).FacetId;
    }
}
