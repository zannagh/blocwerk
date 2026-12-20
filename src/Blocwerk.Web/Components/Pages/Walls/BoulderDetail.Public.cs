// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;

namespace Blocwerk.Web.Components.Pages.Walls;

public partial class BoulderDetail
{
    // Comments, clips and activity of the members who share, for a guest of a public wall; nobody else's is ever read.
    private PublicGuestBoulder? guestContent;

    private async Task LoadPublicBoulderAsync()
    {
        _isAnonymous = true;
        _showGradeForm = false;
        SyncBoulderEditLease();
        _summary = new(0, false, false);
        _activityFeed = null;
        _commentList = null;
        _betaVideos = null;
        guestContent = null;
        var key = (WallId, BoulderId);
        var page = await PublicReader.ReadAsync(key.WallId, key.BoulderId);
        var content = page?.Wall.Boulders.Any(b => b.Id == key.BoulderId) == true ? await PublicReader.BoulderAsync(key.WallId, key.BoulderId) : PublicGuestBoulder.None;
        if (key != (WallId, BoulderId) || !IsPublicGuest)
        {
            return;
        }

        if (page is null || content is null)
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

        guestContent = content;
        _livePhotoSha = page.PhotoSha;
        await ResolveRenderHoldsAsync();
        await LoadWallHolds();
        await LoadPanelData();
    }
}
