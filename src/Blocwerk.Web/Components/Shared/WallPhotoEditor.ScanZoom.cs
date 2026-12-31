// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.ScanView;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The sharp picture of the wall's 3D scan under the holds when zoomed in (<see cref="ScanZoomSources"/>, scan-zoom.js).
/// The holds belong to the panel photo and the scan can be a few pixels off, so it can be switched off to compare.
/// The magnifier stays on the photo.
/// </summary>
public partial class WallPhotoEditor
{
    private ScanZoomSources scan = ScanZoomSources.None;
    private (Guid Panel, string Photo)? scanAsked;
    private (Guid Panel, string Photo)? scanRead;
    private bool sharpPicture = true;
    private string? shownScan;

    /// <summary>
    /// The panel whose photo is edited. Null, the default, for every editor that draws something else than a panel's
    /// current photo, or does not offer the sharp picture.
    /// </summary>
    [Parameter]
    public Guid? ScanPanelId { get; set; }

    [Inject]
    private IScanViewService ScanViews { get; set; } = default!;

    /// <summary>What the layer reads; null without tiles for this very photo, so never an earlier photo's after a crop.</summary>
    private string? ScanValue =>
        ScanPanelId is { } panel && scanRead == (panel, EffectivePhotoUrl) ? scan.Zoom(panel) : null;

    private bool HasSharpPicture => ScanValue is not null;

    /// <summary>Reads the sources once per panel photo. The editor draws and can be used meanwhile.</summary>
    protected override async Task OnParametersSetAsync()
    {
        if (ScanPanelId is not { } panel || !RendererInfo.IsInteractive)
        {
            return;
        }

        var wanted = (panel, EffectivePhotoUrl);
        if (scanAsked == wanted)
        {
            return;     // read, or being read: a page that draws again meanwhile does not ask twice
        }

        scanAsked = wanted;
        var read = await ScanZoomSources.LoadAsync(ScanViews, WallId, Logger);
        if (scanAsked == wanted)
        {
            (scan, scanRead) = (read, wanted);
        }
    }

    private async Task ToggleSharpPicture()
    {
        sharpPicture = !sharpPicture;
        await SaveViewPreferenceAsync();
    }

    /// <summary>A layer that has just come up is filled at once: scan-zoom.js would else wait for the next touch.</summary>
    private async Task ShowSharpPictureAsync()
    {
        var value = sharpPicture ? ScanValue : null;
        if (value == shownScan)
        {
            return;
        }

        shownScan = value;
        if (value is not null)
        {
            await JS.InvokeVoidAsync("bwScanZoom.refresh");
        }
    }
}
