// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Web.State;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// One load of the wall, in named steps: who looks, what they may do, and what is read for the page.
/// </summary>
public partial class WallDetail
{
    // withMemberData: the activity, members and kiosk consent too (the first load of a wall), read alongside the rest.
    private async Task LoadWall(bool withMemberData = false)
    {
        var wallId = WallId;
        ForgetOtherWallsAnswers();

        if (!string.IsNullOrEmpty(ShareToken))
        {
            await ReadSharedWallAsync();
        }
        else if (!await ReadOwnWallAsync())
        {
            return;
        }

        // The one place the anonymous "+ New" button is decided, and it asks the server's own gate.
        // Only worth a round-trip for a session that has no signed-in user; anybody else creates on
        // their own authority. This is the only place that can turn it on; another wall's answer is forgotten
        // before (ForgetOtherWallsAnswers), and a reload of the same wall keeps its answer until here.
        _canCreateAnonymously = _isAnonymous
            && _wall != null
            && await BoulderService.CanCreateAnonymouslyAsync(WallId);

        _unavailable = _wall == null;
        if (_wall == null)
        {
            await LoadOpenUpdateAsync();
            OpenReviewFromDeepLink();
            return;
        }

        var wall = _wall;
        CopyEditedParts(wall);

        if (!await ApplyStoredListFilterAsync(wallId))
        {
            return;
        }

        await ReadWallPartsAsync(wall, withMemberData);
        ApplyWallParts(wall);
    }

    private void ForgetOtherWallsAnswers()
    {
        // Cleared before ANY branch that can return when the wall changes, so no path out of this method
        // can leave last wall's answer standing while _wall already points at the next one. The early
        // return on the login redirect clears it itself: a render still happens before the navigation
        // completes, and a stale true would offer "+ New" for a wall this tablet may not even write to.
        // A reload of the SAME wall keeps the answer until the gate below re-asks, so a tablet coming
        // back to its list does not see "+ New" blink off and on.
        if (_wall?.Id != WallId)
        {
            _canCreateAnonymously = false;
            _offerTraining = false;
        }
    }

    // Behind a share link: the token names the wall, and a signed-in member of it keeps their own rights.
    private async Task ReadSharedWallAsync()
    {
        _wall = await WallService.GetWallByShareTokenAsync(ShareToken!);
        _isAnonymous = true;
        _isAdmin = false;
        _isModerator = false;
        _isMember = false;
        _isGuest = false;

        try
        {
            var user = await CurrentUserService.GetCurrentUserAsync();
            if (_wall is not null && await Standings.OfAsync(_wall, user.Id) is { IsMember: true } caller)
            {
                _currentUserId = user.Id;
                _isAnonymous = false;
                _isMember = true;
                (_isAdmin, _isModerator, _isGuest) = (caller.IsAdmin, caller.IsModerator, caller.IsGuest);
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            // No signed-in user behind the share link; the viewer stays anonymous.
            Logger.LogDebug(ex, "Share-token viewer of wall {WallId} is not signed in", WallId);
        }
    }

    // False when the viewer was sent to sign in, and there is nothing further to read.
    private async Task<bool> ReadOwnWallAsync()
    {
        try
        {
            _wall = await Cache.GetWallAsync(WallId);
            if (_wall != null)
            {
                var user = await CurrentUserService.GetCurrentUserAsync();
                var caller = await Standings.OfAsync(_wall, user.Id);
                _currentUserId = user.Id;
                _isMember = caller.IsMember;
                (_isAdmin, _isModerator, _isGuest) = (caller.IsAdmin, caller.IsModerator, caller.IsGuest);
            }
        }
        catch (UnauthorizedAccessException)
        {
            // A registered tablet with nobody picked yet is the kiosk's RESTING state, not a
            // signed-out visitor, and bouncing it to a login page it is not meant to complete is
            // what made a freshly paired tablet spin: /account/login sent it to /oauth-select and
            // every way back here threw again. It views its own wall read-only instead, on the
            // same _isAnonymous machinery a share-token viewer uses — writes still need a picked
            // user. EVERY other anonymous caller, including a kiosk pointed at somebody else's
            // wall, still goes to sign in exactly as before.
            if (!KioskViewing.AllowsAnonymousViewOf(KioskContext, WallId))
            {
                _canCreateAnonymously = false;
                Navigation.NavigateTo("/account/login", replace: true);
                return false;
            }

            _isAnonymous = true;
            _currentUserId = Guid.Empty;
            _isMember = false;
            _isAdmin = false;
            _isModerator = false;
        }

        return true;
    }

    private void CopyEditedParts(Wall wall)
    {
        // Clone the holds/border points: _wall now comes from the shared per-circuit cache and
        // the photo editor mutates these in place while dragging. Editing the cached instances
        // directly would leak uncommitted edits back into the cache on discard/navigate-away.
        _holds = wall.Holds.Select(h => h.Clone()).ToList();
        _borderPoints = wall.BorderPoints?.Select(p => new ShapePoint { Dx = p.Dx, Dy = p.Dy }).ToList() ?? [];
    }

    private async Task ReadWallPartsAsync(Wall wall, bool withMemberData)
    {
        // Independent reads, side by side instead of one after another: each opens its own context, and their
        // continuations still run one at a time on this circuit. Each writes only its own fields.
        var loads = new List<Task> { LoadOpenUpdateAsync(), LoadPanels(), LoadHoldLinksAsync(), LoadBoulderItemsAsync(wall), LoadStylesAsync() };
        if (withMemberData && !_isAnonymous)
        {
            loads.Add(LoadActivity(0));
            if (_isMember)
            {
                loads.Add(LoadMembersAsync());
                loads.Add(LoadKioskConsent());
            }
        }

        await Task.WhenAll(loads);
    }

    private void ApplyWallParts(Wall wall)
    {
        OpenReviewFromDeepLink();
        ComputeHoldLinkCount();
        _boulders = _items.Select(i => i.Boulder).ToList();
        ComputeReconciledHoldCounts();

        if (!string.IsNullOrEmpty(wall.JoinToken))
        {
            _shareLink = $"{Navigation.BaseUri}join/{wall.JoinToken}";
        }
    }

    /// <summary>
    /// Loads the wall's live panels for the multi-image viewer. Every wall is a big wall now (a
    /// centre panel at 0,0). A failed read (e.g. an anonymous share viewer who can't enumerate
    /// panels) leaves an empty list and falls back to the flat-photo view.
    /// </summary>
    private async Task LoadPanels()
    {
        if (_wall is null)
        {
            _livePanels = [];
            _editingPanel = null;
            return;
        }

        try
        {
            var panels = await WallPanelService.GetPanelsAsync(WallId);
            _livePanels = panels.Where(p => p.IsLive).ToList();
            panelsReadFor = _wall.Id;
        }
        catch (Exception ex)
        {
            Logger.Log(ex is UnauthorizedAccessException ? LogLevel.Debug : LogLevel.Warning, ex, "Could not read the panels of wall {WallId}", WallId);

            // The panels of this wall that were read before stay, and an editor open on one of them with them.
            if (ex is UnauthorizedAccessException || panelsReadFor != _wall.Id)
            {
                _livePanels = [];
                panelsReadFor = null;
            }
        }

        // Keep the edited-panel selection pointing at a panel that still exists after a reload.
        if (_editingPanel is not null && _livePanels.All(p => p.Id != _editingPanel.Id))
        {
            _editingPanel = _livePanels.Count > 0 ? _livePanels[0] : null;
        }
    }
}
