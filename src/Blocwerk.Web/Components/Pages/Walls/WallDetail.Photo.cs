// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Forms;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The wall's photo: the first one, the search for its holds, and what is drawn anew after it.
/// </summary>
public partial class WallDetail
{
    private int overlayVersion;

    private (bool Visible, bool CanRetry) PhotoAccess =>
        InitialPhotoStatus.Access(_isMember, _isGuest, _isAdmin, KioskContext.IsKiosk, ShareToken);

    // Part of the search line's key: the line reads it once, and a photo uploaded on this page makes it true later.
    private bool PhotoSearchDue => _livePanels.Any(p => p.DetectionPending);

    // The wall whose first scan is on its way; another wall opened on this page is not meant.
    private Guid? scanUnderWay;

    private async Task RefreshPhotoAsync()
    {
        Cache.InvalidateWall(WallId);
        await LoadWall();
        overlayVersion++;
    }

    private async Task SuggestColorsAsync()
    {
        try
        {
            var result = await HoldColors.SuggestMissingAsync(WallId);
            await RefreshPhotoAsync();
            await ShowToast(result.Summary());
        }
        catch (Exception ex)
        {
            await ShowToast(Blocwerk.Web.Components.Shared.ActionErrorText.Sentence(ex, Logger, "Could not find hold colours. Try again.", WallId));
        }
    }

    private async Task OnPhotoSelected(InputFileChangeEventArgs e)
    {
        try
        {
            var (photo, type) = await BrowserWallPhoto.ReadAsync(e.File, Converter);
            await WallService.UploadFirstPhotoAsync(WallId, photo, type);
            await LoadWall();
            await ShowToast("Photo uploaded. Its holds are being searched for.");
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Photo upload failed for wall {WallId}", WallId);
            await ShowToast(ex is UserFacingException ? ex.Message : "Photo upload failed. Try again.");
        }
    }
}
