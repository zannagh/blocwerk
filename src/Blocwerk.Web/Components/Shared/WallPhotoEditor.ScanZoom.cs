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
    private ScanZoomSources? scan;
    private (Guid Panel, string Sha)? scanTried;
    private bool scanFailed;
    private bool scanReading;
    private bool scanGone;
    private bool sharpPicture = true;
    private string? shownScan;

    /// <summary>
    /// The panel whose photo is edited. Null, the default, for every editor that draws something else than a panel's
    /// current photo, or does not offer the sharp picture.
    /// </summary>
    [Parameter]
    public Guid? ScanPanelId { get; set; }

    /// <summary>The hash of the photo that panel shows here: tiles of any other photo stay away.</summary>
    [Parameter]
    public string? ScanPhotoSha { get; set; }

    [Inject]
    private IScanViewService ScanViews { get; set; } = default!;

    private string? ScanValue =>
        ScanPanelId is { } panel && ScanPhotoSha is { } sha ? scan?.Zoom(panel, sha) : null;

    private bool HasSharpPicture => ScanValue is not null;

    private async Task ToggleSharpPicture()
    {
        sharpPicture = !sharpPicture;
        await SaveViewPreferenceAsync();
    }

    /// <summary>
    /// After a render: reads the sources where they are wanted, which the editor never waits to draw for, and fills a layer
    /// that has just come up, as scan-zoom.js would else wait for the next touch. A wall without any is not drawn again.
    /// </summary>
    private async Task ShowSharpPictureAsync()
    {
        // First what is on the page now, also for a layer that has just gone: the next one is filled again.
        var value = sharpPicture ? ScanValue : null;
        if (value != shownScan)
        {
            shownScan = value;
            if (value is not null)
            {
                await JS.InvokeVoidAsync("bwScanZoom.refresh");
            }
        }

        if (await ReadScanSourcesAsync() && !scanGone && ScanValue is not null)
        {
            StateHasChanged();      // the render after this one fills the layer
        }
    }

    /// <summary>Reads until nothing more is wanted, also for a panel stepped to meanwhile; true when it read.</summary>
    private async Task<bool> ReadScanSourcesAsync()
    {
        var read = false;
        while (!scanGone && !scanReading && WantedScanRead() is { } wanted)
        {
            (scanReading, scanTried, read) = (true, wanted, true);
            var sources = await ScanZoomSources.TryLoadAsync(ScanViews, WallId, Logger);
            (scanReading, scanFailed, scan) = (false, sources is null, sources ?? scan);
        }

        return read;
    }

    /// <summary>
    /// Once per opened editor, and again for a panel whose tiles are of another photo, as after a crop. A failed read is
    /// tried again at the next panel.
    /// </summary>
    private (Guid Panel, string Sha)? WantedScanRead()
    {
        if (ScanPanelId is not { } panel || ScanPhotoSha is not { } sha)
        {
            return null;
        }

        if (scanFailed && scanTried?.Panel != panel)
        {
            scanTried = null;
        }

        var wanted = (panel, sha);
        return scanTried != wanted && (scan is null || scan.IsStale(WallId, panel, sha)) ? wanted : null;
    }
}
