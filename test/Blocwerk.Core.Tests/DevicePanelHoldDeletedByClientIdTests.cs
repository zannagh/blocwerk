// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Web.Controllers;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A new hold that is deleted before the app learned its id (the answer to its add was lost) is named by the app's own id
/// for it: it goes, and does not come back with the next load.
/// </summary>
public sealed class DevicePanelHoldDeletedByClientIdTests
{
    [Fact]
    public async Task ANewHoldDeletedByItsClientId_IsGone_AndAnsweredByThatId()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var clientId = await AddAsync(f);

        var done = await DeleteAsync(f, clientId);
        var again = await DeleteAsync(f, clientId);

        Assert.Equal(2, done.Holds.Count);      // the centre and the edge hold, which were there before
        Assert.Equal(2, again.Holds.Count);
    }

    [Fact]
    public async Task DeletedBeforeItsAddRuns_ItIsNeverAdded()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var clientId = Guid.NewGuid();

        await DeleteAsync(f, clientId);      // the rest of the batch with its add has not got that far
        var after = await AddAsync(f, clientId);

        Assert.Equal(2, after.Holds.Count);
    }

    [Fact]
    public async Task NamedByBothItsIds_ItIsDeletedOnce()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var clientId = Guid.NewGuid();
        var saved = await AddAsync(f, clientId);

        var done = await DeleteAsync(f, clientId, saved.SavedIds[clientId]);

        Assert.Equal(2, done.Holds.Count);
    }

    [Fact]
    public async Task WhileItsAddIsStillBeingSaved_TheDeletionIsNotCountedAsDone()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var clientId = Guid.NewGuid();
        await new DeviceWriteReceiptService(f.Harness.DbContextFactory)
            .ClaimAsync(f.Harness.Owner.Id, clientId, DevicePanelHoldsController.ReceiptKind, f.PanelId, default);

        var stopped = DevicePanelHoldsControllerTests.Value<DevicePanelHoldBatchFailed>(
            await DevicePanelHoldsControllerTests.Controller(f).Save(
                f.Harness.WallId, f.PanelId, new DevicePanelHoldBatchRequest { Deleted = [clientId] }, default),
            409);

        Assert.Equal(DevicePanelHoldsController.StillSaving, stopped.Message);
        Assert.DoesNotContain(clientId, stopped.Saved.AlreadyGone);
    }

    [Fact]
    public async Task AddedAndDeletedInOneBatch_IsRefused()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var clientId = Guid.NewGuid();
        var batch = new DevicePanelHoldBatchRequest
        {
            Added = [new DevicePanelHoldAdd { ClientId = clientId, X = 0.2, Y = 0.2, Radius = 0.02 }],
            Deleted = [clientId],
        };

        var refused = DevicePanelHoldsControllerTests.Value<ApiErrorResponse>(
            await DevicePanelHoldsControllerTests.Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 400);

        Assert.Equal(DevicePanelHoldBatchRequest.AddedAndDeleted, refused.Message);
    }

    private static async Task<Guid> AddAsync(PanelCropFixture f)
    {
        var clientId = Guid.NewGuid();
        await AddAsync(f, clientId);
        return clientId;
    }

    private static async Task<DevicePanelHoldBatchResponse> AddAsync(PanelCropFixture f, Guid clientId) =>
        DevicePanelHoldsControllerTests.Value<DevicePanelHoldBatchResponse>(
            await DevicePanelHoldsControllerTests.Controller(f).Save(
                f.Harness.WallId,
                f.PanelId,
                new DevicePanelHoldBatchRequest { Added = [new DevicePanelHoldAdd { ClientId = clientId, X = 0.2, Y = 0.2, Radius = 0.02 }] },
                default),
            200);

    private static async Task<DevicePanelHoldBatchResponse> DeleteAsync(PanelCropFixture f, params Guid[] ids) =>
        DevicePanelHoldsControllerTests.Value<DevicePanelHoldBatchResponse>(
            await DevicePanelHoldsControllerTests.Controller(f).Save(
                f.Harness.WallId, f.PanelId, new DevicePanelHoldBatchRequest { Deleted = [.. ids] }, default),
            200);
}
