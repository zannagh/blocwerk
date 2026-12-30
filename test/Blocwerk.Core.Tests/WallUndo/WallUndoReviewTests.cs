// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallUndo;

/// <summary>Boulders set offline, edits during an update's confirm, what the preview loads and lists, unreadable models.</summary>
public class WallUndoReviewTests
{
    [Fact]
    public async Task ABoulderSetOffline_BeforeANormalUpdate_IsKeptAsHistoric_AndDoesNotBlockTheQueue()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var id = Guid.NewGuid();

        var result = await Offline(s).Create(new CreateBoulderRequest
        {
            Id = id, WallId = s.WallId, Name = "Set offline", Holds = [new BoulderHoldDto { HoldId = s.Old[0] }, new BoulderHoldDto { HoldId = s.Old[3] }],
        });

        Assert.IsType<OkObjectResult>(result);
        var boulder = await s.BoulderAsync(id);
        Assert.True(boulder.IsHistoric);
        Assert.Equal(2, boulder.Generation);
        Assert.Equal(new[] { s.Old[0], s.Old[3] }.Order(), (await s.HoldsOfAsync(id)).Order());

        // Its setter moves it over as any historic boulder.
        await s.H.BoulderService.ReviseBoulderAsync(id, [new(s.TwinId)]);
        Assert.False((await s.BoulderAsync(id)).IsHistoric);
    }

    [Fact]
    public async Task AnOfflineReviseWithOldHolds_IsRefusedForGood_NotRetried()
    {
        using var s = await UndoScenario.UpdatedAsync();

        var result = await Offline(s).Revise(s.Plain, new ReviseBoulderRequest { Name = "Plain", Holds = [new BoulderHoldDto { HoldId = s.Old[2] }] });

        Assert.Equal(400, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.Equal(400, OfflineBouldersController.PermanentGuards[BoulderService.WallChangedMessage]);
    }

    [Fact]
    public async Task AnEditRightAfterTheUpdateWasSaved_IsNotPartOfTheUpdate()
    {
        using var s = await UndoScenario.UpdatedAsync(factory: x => new HookedFactory(x, new AfterFirstSave(
            () => x.H.BoulderService.ReviseBoulderAsync(x.Plain, [new(x.TwinId), new(x.NewHoldId)]))));

        Assert.Equal(["Plain"], (await s.UndoAsync()).BouldersKept);
        Assert.Contains(s.NewHoldId, await s.HoldsOfAsync(s.Plain));
    }

    [Fact]
    public async Task ThePreview_LoadsNoPhotos()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var log = new SqlLog();

        Assert.NotNull(await s.Service(factory: new HookedFactory(s, log)).PreviewAsync(s.WallId));

        Assert.NotEmpty(log.Columns);
        Assert.DoesNotContain(log.Columns, c => c.Contains("Photo\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AHoldDeletedSince_IsListedAsComingBack()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(async db =>
        {
            await Data.HoldDeletion.PrepareHoldForDeleteAsync(db, s.TwinId);
            db.Holds.Remove(await db.Holds.SingleAsync(h => h.Id == s.TwinId));
        });

        Assert.Equal(["Old 0 (centre panel)"], (await s.PreviewAsync()).HoldsBack);
    }

    [Fact]
    public async Task AnEarlierModelThatCannotBeRead_IsNotShown()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(db =>
        {
            db.WallGeometryModels.Add(new WallGeometryModel
            {
                WallId = s.WallId, Json = "not json", Source = "test", CreatedAt = DateTimeOffset.UtcNow.AddDays(-30), RetiredAt = DateTimeOffset.UtcNow,
            });
            db.WallGeometryModels.Add(new WallGeometryModel { WallId = s.WallId, Json = "{}", Source = "test", IsActive = true });
            return Task.CompletedTask;
        });

        Assert.Equal(WallUndoModelKind.Hidden, (await s.UndoAsync()).Model);
    }

    [Fact]
    public async Task TheAnswerToTheDevice_SaysTheBoulderIsHistoric()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var id = Guid.NewGuid();

        var result = await Offline(s).Create(new CreateBoulderRequest
        {
            Id = id, WallId = s.WallId, Name = "Set offline", Holds = [new BoulderHoldDto { HoldId = s.Old[0] }],
        });

        var body = System.Text.Json.JsonSerializer.Serialize(Assert.IsType<OkObjectResult>(result).Value, System.Text.Json.JsonSerializerOptions.Web);
        Assert.Contains("\"isHistoric\":true", body);
    }

    private static OfflineBouldersController Offline(UndoScenario s) => new(s.H.BoulderService, s.H.CurrentUser, s.H.WallHoldTypes);
}
