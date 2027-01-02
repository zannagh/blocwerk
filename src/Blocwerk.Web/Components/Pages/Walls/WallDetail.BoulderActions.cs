// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// What the boulder list does with a boulder, and what it asks about one.
/// </summary>
public partial class WallDetail
{
    private Task<Dictionary<Guid, List<HoldUsageRef>>> LoadHoldUsage() =>
        BoulderService.GetHoldUsageAsync(WallId);

    private int? ReconciledHoldCount(Boulder boulder) =>
        _reconciledHoldCounts.TryGetValue(boulder.Id, out var count) ? count : null;

    private async Task PublishBoulder(Boulder boulder)
    {
        try
        {
            await BoulderService.PublishBoulderAsync(boulder.Id);
            await LoadWall();
            await ShowToast($"\"{boulder.Name}\" published");
        }
        catch (Exception ex)
        {
            await ShowToast(ActionErrorText.Describe(ex, Logger, "Publish failed", WallId));
        }
    }

    private async Task ArchiveBoulder(Boulder boulder)
    {
        try
        {
            await BoulderService.ArchiveBoulderAsync(boulder.Id);
            await LoadWall();
            await ShowToast($"\"{boulder.Name}\" archived");
        }
        catch (Exception ex)
        {
            await ShowToast(ActionErrorText.Describe(ex, Logger, "Archive failed", WallId));
        }
    }

    private async Task UnarchiveBoulder(Boulder boulder)
    {
        try
        {
            await BoulderService.UnarchiveBoulderAsync(boulder.Id);
            await LoadWall();
            await ShowToast($"\"{boulder.Name}\" restored");
        }
        catch (Exception ex)
        {
            await ShowToast(ActionErrorText.Describe(ex, Logger, "Restore failed", WallId));
        }
    }
}
