// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.State;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// When the page loads its wall: first drawing, another wall on the same page, and a change made elsewhere.
/// </summary>
public partial class WallDetail
{
    // The wall the loaded state belongs to, so OnParametersSetAsync can tell a real wall change from
    // an ordinary re-render or a query-only navigation.
    private Guid _loadedWallId;
    private string? _loadedShareToken;

    protected override async Task OnInitializedAsync()
    {
        await DecideGuestAsync(WallId);
        // The prerender pass loads nothing and shows "Loading...": the interactive render replaces its output anyway,
        // so loading the wall there doubled every visit's server work and held the navigation's response for it.
        if (!RendererInfo.IsInteractive)
        {
            if (!IsPublicGuest) await RedirectSignedOutOnPrerenderAsync();
            return;
        }

        Cache.Changed += OnCacheChanged;

        // Back from a boulder: the page as it was left renders at once, and the load below refreshes it.
        var restored = !IsPublicGuest && RestoreFromPageMemory();
        await RefreshPageAsync(restored, () => LoadWallAndListFiltersAsync(restored));
    }

    // Navigating from one wall to another keeps this component alive — same route template, new
    // parameters — so without this the page would keep showing the wall it first loaded. A pure
    // ?view= change needs no reload: InitialCarouselPage recomputes and the carousel repositions on
    // the parameter change.
    protected override async Task OnParametersSetAsync()
    {
        if (!RendererInfo.IsInteractive || (_loadedWallId == WallId && _loadedShareToken == ShareToken))
        {
            return;
        }

        RememberPage();

        // Drop the old wall first: it puts the page back on its "Loading..." state, which also
        // recreates the carousel so it opens on the new wall's initial page rather than wherever the
        // user had swiped the previous one.
        // The search is a lookup on the wall it was typed on: whatever this wall's filters turn out to be, it starts
        // without one.
        _wall = null;
        _unavailable = false;
        _jobsOpen = false;
        _show3D = false;
        searchWatched = null;

        // A tap on Edit that still waits was meant for the wall before.
        _editAfterRefresh = false;
        CloseSearch();
        StateHasChanged();
        await DecideGuestAsync(WallId);
        await LoadWallAndListFiltersAsync(restored: false);
    }

    private async Task LoadCurrentWall()
    {
        _loadedWallId = WallId;
        _loadedShareToken = ShareToken;
        if (IsPublicGuest)
        {
            await LoadPublicWallAsync();
            return;
        }

        _isAnonymous = false;
        await LoadWall(withMemberData: true);
        await OpenJobListForPhotoWorkAsync();
    }

    /// <summary>
    /// Live-refresh when this wall (or one of its boulders) changes on any circuit — so a co-owner's
    /// edit shows up without a reload. Skipped while this user is editing, so a background reload
    /// never clobbers in-progress hold edits; their own post-save <see cref="LoadWall"/> covers that.
    /// </summary>
    private void OnCacheChanged(WallCacheChange change)
    {
        if (IsPublicGuest || change.Scope == WallCacheChangeScope.WallList || change.WallId != WallId || _isEditing)
        {
            return;
        }

        _ = InvokeAsync(async () =>
        {
            // Asked again: the tap on Edit may have come before this turn.
            if (_isEditing || _disposed)
            {
                return;
            }

            await RefreshPageAsync(onScreen: true, () => LoadWall());
            if (change.Scope == WallCacheChangeScope.Wall)
            {
                await OpenJobListForPhotoWorkAsync();
            }

            StateHasChanged();
        });
    }
}
