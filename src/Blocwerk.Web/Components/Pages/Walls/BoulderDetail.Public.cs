// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Walls;

public partial class BoulderDetail
{
    private async Task LoadPublicBoulderAsync()
    {
        _isAnonymous = true;
        _showGradeForm = false;
        SyncBoulderEditLease();
        _summary = new(0, false, false);
        _activityFeed = null;
        _commentList = null;
        _betaVideos = null;
        var key = (WallId, BoulderId);
        var page = await PublicReader.ReadAsync(key.WallId, key.BoulderId);
        if (key != (WallId, BoulderId) || !IsPublicGuest)
        {
            return;
        }

        if (page is null)
        {
            EndPublicView();
            return;
        }

        GuestPage = page;
        _boulder = page.Wall.Boulders.SingleOrDefault(b => b.Id == BoulderId);
        if (_boulder is null)
        {
            return;
        }

        _livePhotoSha = page.PhotoSha;
        await ResolveRenderHoldsAsync();
        await LoadWallHolds();
        await LoadPanelData();
    }
}
