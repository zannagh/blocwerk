// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The way into a wall update: the open one, the deep link to its review, what follows it, and update mode.
/// </summary>
public partial class WallDetail
{
    /// <summary>Deep link from "Update panels + 3D": <c>?update=review&amp;session={id}</c> opens that wall update once.</summary>
    [SupplyParameterFromQuery(Name = "update")]
    public string? Update { get; set; }

    /// <summary>The update session the "Update panels + 3D" run prepared; the review opens only while it is still the open one.</summary>
    [SupplyParameterFromQuery(Name = "session")]
    public Guid? UpdateSession { get; set; }

    private bool updateDeepLinkUsed;

    private void OpenReviewFromDeepLink()
    {
        if (updateDeepLinkUsed || !_isAdmin || KioskContext.IsKiosk || _openUpdate is null || _openUpdate.Id != UpdateSession
            || !string.Equals(Update, "review", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        updateDeepLinkUsed = true;
        _showBigUpdate = true;
    }

    private void OpenBigUpdate()
    {
        _showBigUpdate = true;
    }

    private async Task CloseBigUpdate()
    {
        _showBigUpdate = false;
        _bigUpdatePrefill = null;
        await LoadWall();
        await LoadOpenUpdateAsync();
    }

    /// <summary>
    /// Probes for an in-flight wall update so the entry point can say one is open and by whom. Admins
    /// only (the probe is admin-gated anyway), and a failure is silent: the button still works, it
    /// just stops advertising the session.
    /// </summary>
    private async Task LoadOpenUpdateAsync()
    {
        _openStepByStep = false;
        if (!_isAdmin)
        {
            _openUpdate = null;
            return;
        }

        try
        {
            _openUpdate = await WallUpdateSessions.GetOpenSessionAsync(WallId);
        }
        catch (Exception ex)
        {
            Logger.LogDebug(ex, "Could not probe the update session of wall {WallId}", WallId);
            _openUpdate = null;
            return;
        }

        // On its own: the run cannot be read on a wall tablet, and failing to read it must not hide the open session (the
        // "an update is in progress" notice), only stop offering it as a step-by-step update.
        _openStepByStep = await StepByStepUpdateProbe.IsStepByStepAsync(
            _openUpdate?.Id,
            KioskContext.IsKiosk,
            () => WallRefreshes.PeekCurrentAsync(WallId),
            ex => Logger.LogDebug(ex, "Could not read the update run of wall {WallId}", WallId));
    }

    private async Task OnBigUpdatePromoted()
    {
        // The update's last step: the offer of training photos, when the wall's owner switched that on.
        _offerTraining = true;
        await LoadWall();
        await ShowToast("Wall updated from new photos");
    }

    private async Task OnUpdateUndone()
    {
        _panelGridKey = Guid.NewGuid();
        await LoadWall();
    }

    private async Task OnToggleMaintenance(ChangeEventArgs e)
    {
        var on = e.Value is bool b && b;
        try
        {
            await WallService.SetMaintenanceAsync(WallId, on);
            await LoadWall();
            await ShowToast(on
                ? "Update mode on — others now see a \"being updated\" notice"
                : "Update mode off — the wall is visible again");
        }
        catch (Exception ex)
        {
            await ShowToast(ActionErrorText.Describe(ex, Logger, "Update mode change failed", WallId));
        }
    }
}
