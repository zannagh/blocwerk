// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.


namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The links between the holds of two panels: the tool that makes them, and saying that they are done.
/// </summary>
public partial class WallDetail
{
    // Whether an editor has declared cross-panel linking done for the generation currently on the
    // wall. Read straight off the loaded wall (no extra round-trip); a promote bumps the wall's
    // generation past the stored one, so the callout comes back on its own. Only equality counts.
    private bool _linksFinalized =>
        _wall is not null && _wall.LinksFinalizedGeneration == _wall.CurrentGeneration;

    // Opens the standalone cross-panel hold-linking tool over the big-wall editor. Editor-gated the
    // same way hold editing is; the tool itself also re-checks the editor role on the server.
    private void OpenLinkTool()
    {
        if (_canEditHolds)
        {
            _showLinkTool = true;
        }
    }

    // Declaring the linking pass done for this generation. Cheap and reversible (the tool carries the
    // way back), so no confirmation; the wall is reloaded so the callout goes without a manual refresh.
    private async Task FinalizeLinks() => await SetLinksFinalized(true);

    private async Task UnfinalizeLinks() => await SetLinksFinalized(false);

    private async Task SetLinksFinalized(bool finalized)
    {
        try
        {
            await WallPanelService.SetHoldLinksFinalizedAsync(WallId, finalized);
            await LoadWall();
            await ShowToast(finalized
                ? "Links finalized — the reminder returns after the next wall update"
                : "Link reminder switched back on");
        }
        catch (UnauthorizedAccessException)
        {
            await ShowToast("You are no longer allowed to change this wall's links.");
        }
        catch (Exception ex)
        {
            // Never surface ex.Message here: the guards phrase their refusals with raw user and wall
            // GUIDs, which is internal detail the person who clicked a button has no use for.
            Serilog.Log.Error(ex, "Changing the link finalization of wall {WallId} failed", WallId);
            await ShowToast("The link status could not be changed. Please try again.");
        }
    }

    private async Task CloseLinkTool()
    {
        _showLinkTool = false;

        // The tool is where links are made and broken, so the links are re-read on the way out.
        await RefreshHoldLinksAsync();
    }
}
