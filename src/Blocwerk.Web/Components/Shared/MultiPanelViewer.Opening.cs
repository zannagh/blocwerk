// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The first panel: its photo and its hold overlay appear in one render.</summary>
public partial class MultiPanelViewer
{
    // True while the first panel's holds are fetched; the viewer draws nothing until then.
    private bool opening;
    private int loadedOverlayVersion;

    /// <summary>
    /// Moves when the panels or their holds were read again: the viewer takes them over in place and stays where it is,
    /// panel and zoom.
    /// </summary>
    [Microsoft.AspNetCore.Components.Parameter]
    public int OverlayVersion { get; set; }

    protected override async Task OnParametersSetAsync()
    {
        if (loadedOverlayVersion == OverlayVersion || _panel is not { } shown)
        {
            return;
        }

        var version = loadedOverlayVersion = OverlayVersion;
        var panel = PanelAfterReload(shown) ?? shown;
        var holds = await FetchHoldsOrNoneAsync(panel);
        var newPhoto = PhotoUrl(panel) != PhotoUrl(shown);
        if (newPhoto)
        {
            // As in GoToAsync: the new holds must not stand on the old photo until the new one has loaded.
            await PreloadOpeningPhotoAsync(panel);
        }

        if (version != OverlayVersion || _panel?.Id != shown.Id)
        {
            return;
        }

        if (newPhoto)
        {
            _fitBoxForPanelId = null;
        }

        _recenterPending |= (panel.Col, panel.Row) != (shown.Col, shown.Row);
        _panel = panel;
        UseHolds(panel, holds);

        // Drawn now: Blazor draws by itself only at the first await above and at the end, after the scan read.
        StateHasChanged();
        await LoadScanOrNoneAsync();
    }

    // The same panel, or the one with the new photo at its place. The start panel when there is none, or when the boulder has
    // left this one: no arrow might lead from there to its holds.
    private WallPanelInfo? PanelAfterReload(WallPanelInfo shown)
    {
        var live = LivePanels;
        var here = live.FirstOrDefault(p => p.Id == shown.Id)
            ?? live.FirstOrDefault(p => p.Col == shown.Col && p.Row == shown.Row);
        var left = here is not null && ArrowMode == ArrowDisplayMode.HoldsOnly
            && HighlightedPanelIds is { Count: > 0 } marked && !marked.Contains(here.Id) && Compare?.HasHoldsAt(here.Col, here.Row) != true;
        return here is null || left ? StartPanel(live) : here;
    }

    private WallPanelInfo? StartPanel(List<WallPanelInfo> live) =>
        live.FirstOrDefault(p => p.Col == StartCol && p.Row == StartRow) ?? live.FirstOrDefault();

    /// <summary>
    /// How long the first panel waits for its holds before the photo is shown without them: the same
    /// bound a panel swap gives its photo preload. A stalled read must not leave the page blank.
    /// </summary>
    internal virtual TimeSpan OpeningWait => TimeSpan.FromSeconds(4);

    // The rule GoToAsync follows for a swap, applied to the first panel: `_panel` drives both the
    // <img src> and the overlay, and Blazor renders at the first await here, so `_panel` is only set
    // once the holds, the scan imagery and the photo itself are in hand. Setting it first is how the
    // photo used to paint a moment before its holds.
    protected override async Task OnInitializedAsync()
    {
        loadedOverlayVersion = OverlayVersion;
        var start = StartPanel(LivePanels);
        if (start is null)
        {
            return;
        }

        if (HoldsByPanel is { Count: > 0 })
        {
            // Preset holds are in hand already: photo and overlay at once, the scan imagery after.
            _panel = start;
            UseHolds(start, await FetchHoldsAsync(start));
            await LoadScanOrNoneAsync();
            return;
        }

        opening = true;
        var holds = FetchHoldsOrNoneAsync(start);
        var scanLoad = LoadScanOrNoneAsync();
        await Task.WhenAny(Task.WhenAll(holds, scanLoad, PreloadOpeningPhotoAsync(start)), Task.Delay(OpeningWait));
        opening = false;
        _panel = start;
        UseHolds(start, holds.IsCompletedSuccessfully ? holds.Result : []);
        await FinishOpeningAsync(start, holds, scanLoad);
    }

    // Too slow: the photo shows alone now; the overlay and the scan imagery join it as they arrive,
    // the overlay only if the viewer is still on this panel. The renders are explicit, because Blazor
    // renders at the FIRST yield of OnInitializedAsync only (and once more when it completes); one
    // that lands after the viewer is gone is dropped by the renderer.
    private async Task FinishOpeningAsync(WallPanelInfo start, Task<List<PanelHold>> holds, Task scanLoad)
    {
        var version = loadedOverlayVersion;
        if (!holds.IsCompleted)
        {
            StateHasChanged();
            var late = await holds;
            if (_panel?.Id == start.Id && version == loadedOverlayVersion)
            {
                UseHolds(start, late);
            }
        }

        if (!scanLoad.IsCompleted)
        {
            StateHasChanged();
            await scanLoad;
        }
    }

    // A failed or cancelled hold read shows the photo without its overlay, never no photo at all.
    private async Task<List<PanelHold>> FetchHoldsOrNoneAsync(WallPanelInfo panel)
    {
        try
        {
            return await FetchHoldsAsync(panel);
        }
        catch (OperationCanceledException ex)
        {
            // A circuit closing mid-read ends up here; nothing is wrong.
            Logger.LogDebug(ex, "Reading the holds of panel {PanelId} was cancelled", panel.Id);
            return [];
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not read the holds of panel {PanelId}", panel.Id);
            return [];
        }
    }

    // The scan imagery is an extra (ScanZoomSources logs its own failures); a cancelled read is none.
    private async Task LoadScanOrNoneAsync()
    {
        try
        {
            await LoadScanViewAsync();
        }
        catch (OperationCanceledException)
        {
            // The plain photo is the view without it.
        }
    }

    // JS interop is not available while prerendering; the photo then simply loads in place. Never
    // faults: a circuit that closes mid-preload would otherwise leave an unobserved exception behind.
    private async Task PreloadOpeningPhotoAsync(WallPanelInfo panel)
    {
        if (!RendererInfo.IsInteractive)
        {
            return;
        }

        try
        {
            await PreloadPhotoAsync(panel);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or JSDisconnectedException)
        {
            // Circuit gone; nothing left to paint.
        }
    }
}
