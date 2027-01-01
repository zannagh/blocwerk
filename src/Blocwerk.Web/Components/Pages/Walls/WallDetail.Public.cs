// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Pages.Walls;

public partial class WallDetail
{
    // A guest's carousel ends with the boulder list: climate and gallery are members' pages and are not built.
    private static readonly string GuestPageViews = string.Join('|', CarouselViews.Take(4));

    private int? GuestPageLimit => IsPublicGuest ? 4 : null;

    private string? GuestPhoto => GuestPage is null ? null : AssetUrls.WallPhoto(WallId, GuestPage.PhotoSha);

    private Task ReloadPublicWallAsync() => LoadPublicWallAsync(keepFilters: true);

    private async Task LoadPublicWallAsync(bool keepFilters = false)
    {
        _isAnonymous = true;
        _isAdmin = _isMember = _isModerator = _isGuest = _canCreateAnonymously = _isEditing = false;
        SyncEditLease();
        _currentUserId = Guid.Empty;
        _members = null;
        _activityItems = null;
        _blockedIds = [];
        _shareLink = null;
        _openUpdate = null;
        _editingPanel = null;
        _editingPanelHolds = [];
        kiosk.DialogOpen = false;
        if (!keepFilters)
        {
            boulderList.Apply(DefaultListFilter);
        }

        var wallId = WallId;
        var page = await PublicReader.ReadAsync(wallId);
        if (wallId != WallId || !IsPublicGuest)
        {
            return;
        }

        if (page is null)
        {
            EndPublicView();
            return;
        }

        GuestPage = page;
        _wall = page.Wall;
        _holds = [.. _wall.Holds];
        _borderPoints = _wall.BorderPoints ?? [];
        _livePanels = page.Panels;
        panelsReadFor = page.Wall.Id;
        _holdLinks = page.Links;
        _styleCatalog = page.Styles;
        _holdTypeCatalog = page.HoldTypes;
        _boulders = [.. _wall.Boulders];
        _items = _boulders.Select(b => new BoulderListItem(b, 0, false, false, false, null, 0, null, [page.Credits[b.Id]])).ToList();
        ComputeReconciledHoldCounts();
    }
}
