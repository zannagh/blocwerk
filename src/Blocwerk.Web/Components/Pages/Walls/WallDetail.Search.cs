// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The search for holds on a new wall's first photo, shown on the photo while it runs (<see cref="Shared.Live.WallSearchLive"/>).
/// It stands where the wall's photo stands, and stays after the end until the viewer goes on: the page reloads behind it.
/// </summary>
public partial class WallDetail
{
    // The wall whose search is shown; another wall opened on this page is not meant.
    private Guid? searchWatched;

    private bool SearchWatched => searchWatched == WallId && !_isEditing;

    private bool OffersLiveSearch => PhotoAccess.Visible && !_isEditing && _livePanels.Count > 0 && (PhotoSearchDue || SearchWatched);

    private string LiveSearchPhoto => AssetUrls.Panel(WallId, _livePanels.FirstOrDefault(p => p.DetectionPending) ?? _livePanels[0]);

    // The page may not have read the stored holds yet when the button comes: the photo or the editor would show none.
    private async Task LeaveSearchAsync(bool edit)
    {
        if (PhotoSearchDue)
        {
            await RefreshPhotoAsync();
        }

        searchWatched = null;
        if (edit && !_isEditing)
        {
            await ToggleEditing();
        }
    }
}
