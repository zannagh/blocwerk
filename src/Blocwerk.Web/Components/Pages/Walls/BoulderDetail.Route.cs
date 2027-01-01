// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <content>What the route names is read: who looks, the boulder, and everything shown with it.</content>
public partial class BoulderDetail
{
    // Only the once-per-instance cache subscription lives here. The route-dependent boulder load runs
    // in OnParametersSetAsync so boulder→boulder navigation, which keeps this component alive under
    // enhanced navigation, actually reloads instead of showing the first boulder. See WallDetail.
    protected override void OnInitialized()
    {
        if (_firstLoad is null)
        {
            Cache.Changed += OnCacheChanged;
        }
    }

    // Reloads whenever the route names a different boulder (or wall, or share token). On a retained
    // component the parameters change without OnInitialized re-running, so without this the page would
    // keep showing the boulder it first loaded — the "wrong boulder after sort/click" bug.
    protected override Task OnParametersSetAsync() =>
        _loadedWallId == WallId && _loadedBoulderId == BoulderId && _loadedShareToken == ShareToken
            ? _firstLoad ?? Task.CompletedTask
            : LoadNextRouteAsync();

    private async Task LoadRouteAsync()
    {
        _loadedWallId = WallId;
        _loadedBoulderId = BoulderId;
        _loadedShareToken = ShareToken;

        // Blank the previous boulder (and everything derived from it) before the new load so a
        // retained component can never flash the wrong boulder, and stale permissions/holds can't
        // survive a load that ends not-found.
        _boulder = null;
        _viewer.Reset();
        ShownHolds.Reset();
        PanelView.Forget();
        _isFavorite = false;
        _isProject = false;
        _rating = new(null, 0, null);
        _publishError = null;
        _statsFeed?.Dispose();
        _statsFeed = null;
        if (await DecideGuestAsync(WallId))
        {
            if (RendererInfo.IsInteractive) await LoadPublicBoulderAsync();
            return;
        }

        OpenStatsFeed();
        if (!_holdsFirstDrawing)
        {
            StateHasChanged();
        }

        await LoadForCurrentRouteAsync();
        await ReadFirstCardsAsync();
        ReleaseStats();
    }

    private async Task LoadForCurrentRouteAsync()
    {
        if (!string.IsNullOrEmpty(ShareToken))
        {
            await ReadByShareTokenAsync();
        }
        else if (!await ReadAsCallerAsync())
        {
            return;
        }

        // The route names a wall AND a boulder, and nothing tied the two together: a boulder from
        // another wall loaded happily under this wall's id, and everything below (holds, panels,
        // photo urls, the activity feed) would then be resolved against the WRONG wall. Treat the
        // mismatch as not-found — the same answer as a boulder that does not exist.
        if (_boulder != null && _boulder.WallId != WallId)
        {
            _boulder = null;
        }

        // Drafts are visible to every wall member now (they just can't be logged until published),
        // so a non-creator is no longer redirected away from a draft.

        if (_boulder != null)
        {
            await LoadBoulderContextAsync();
        }
        else
        {
            await LeadToSectionAsync();
        }
    }

    // A share link: whoever is no member of the wall reads as a guest.
    private async Task ReadByShareTokenAsync()
    {
        _viewer.IsAnonymous = true;
        try
        {
            var user = await CurrentUserService.GetCurrentUserAsync();

            // Ticks, comments and favorites are for the wall's members, and the services refuse anyone else.
            // A signed-in NON-member on the share link therefore reads like a guest (as on WallDetail) and is
            // offered the join link instead of buttons that could only fail.
            if (await WallService.IsMemberAsync(WallId))
            {
                _viewer.UserId = user.Id;
                _viewer.IsAnonymous = false;
            }
            else
            {
                _viewer.IsShareGuest = true;
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            // No signed-in user behind the share link; the viewer stays anonymous.
            Logger.LogDebug(ex, "Share-token viewer of boulder {BoulderId} is not signed in", BoulderId);
        }

        // Boulder and token as they are now: the route may have changed while the viewer was read.
        _boulder = await BoulderService.GetBoulderByShareTokenAsync(BoulderId, ShareToken!);
    }

    // The wall's own address. False when the caller is sent to sign in instead.
    private async Task<bool> ReadAsCallerAsync()
    {
        try
        {
            var user = await CurrentUserService.GetCurrentUserAsync();
            _viewer.UserId = user.Id;
            _viewer.IsAppAdmin = DeleteButtons.IsModerator(isWallAdmin: false, user.Role, KioskContext.IsKiosk);
            await LoadBoulder();
        }
        catch (UnauthorizedAccessException)
        {
            // Same rule as the wall page, and for the same reason: a registered tablet with
            // nobody picked reads its own wall's boulders read-only rather than being sent to a
            // login it cannot complete. Opening a boulder IS what the tablet is for. Everyone
            // else anonymous — and a kiosk aimed at another wall — still goes to sign in.
            if (!KioskViewing.AllowsAnonymousViewOf(KioskContext, WallId))
            {
                Navigation.NavigateTo("/account/login", replace: true);
                return false;
            }

            _viewer.IsAnonymous = true;
            _viewer.UserId = Guid.Empty;
            await LoadBoulder();
        }

        return true;
    }

    private async Task LoadBoulderContextAsync()
    {
        _viewer.IsCreator = _boulder!.CreatedByUserId == _viewer.UserId;

        // A setter (or co-setter) of this boulder may edit/revise/publish it just like the
        // creator — the server enforces the same rule. Meaningless for an anonymous viewer.
        _viewer.IsSetter = !_viewer.IsAnonymous && _boulder.Setters.Any(s => s.UserId == _viewer.UserId);

        // A wall admin (a WallRole.Admin member of this wall) may revise ANY boulder on the
        // wall, not only the ones they created — same membership-role check used across the
        // wall UI. Only meaningful for a signed-in viewer on the normal (non-share) path; the
        // boulder's own Wall include carries no Members, so read the wall from the cache.
        if (!_viewer.IsAnonymous && string.IsNullOrEmpty(ShareToken))
        {
            // The wall owner counts as an admin even without an explicit Admin member row, and so does an admin
            // of the wall's gym, matching WallAdminGuard on the server — otherwise they would be offered no revise
            // entry point yet the server would accept the revise.
            // Not the cached wall: it carries every hold's outline, and this page needs none of them.
            var caller = await Standings.ReadAsync(WallId, CurrentUserService);
            _viewer.IsAdmin = caller?.IsAdmin == true;
            _viewer.IsGuest = caller?.IsGuest == true;
            _viewer.CanWriteAttempts = caller?.IsMember == true;
        }

        ShownHolds.HoldIds = _boulder.BoulderHolds.Select(bh => bh.HoldId).ToHashSet();

        // A live boulder may now be fully re-edited by the creator or a wall admin even after
        // others have sent it, so there is no longer a "sent by others" gate to pre-compute here.

        // A boulder whose holds are all gone from today's panels can only be read on the old wall, so
        // open THAT one; a carried boulder still renders on today's wall and opens there.
        await ShownHolds.ResolveHistoricGenerationAsync();
        ShownHolds.ShowHistoric = await ShownHolds.ShouldOpenHistoricAsync();
        await ShownHolds.ResolveRenderHoldsAsync();
        await ShownHolds.LoadWallHoldsAsync();
        await PanelView.LoadAsync();
        if (!_viewer.IsAnonymous)
        {
            _isFavorite = await FeedbackService.IsFavoritedAsync(BoulderId);
            _isProject = ShowsProjects && await ProjectService.IsProjectAsync(BoulderId);
            _rating = await FeedbackService.GetRatingAsync(BoulderId);
        }
    }
}
