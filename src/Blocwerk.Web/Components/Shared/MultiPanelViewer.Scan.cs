// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Core.Services.ScanView;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The scan imagery behind the photo (<see cref="ScanZoomSources"/>).</summary>
public partial class MultiPanelViewer
{
    private ScanZoomSources scan = ScanZoomSources.None;

    [Inject]
    private IScanViewService ScanViews { get; set; } = null!;

    [Inject]
    private ILogger<MultiPanelViewer> Logger { get; set; } = null!;

    private async Task LoadScanViewAsync()
    {
        // A share link and an old generation never show it, so they do not ask.
        if (!HistoricMode && string.IsNullOrEmpty(ShareToken))
        {
            scan = await ScanZoomSources.LoadAsync(ScanViews, WallId, Logger, publicGuest: GuestPage is not null);
        }
    }

    private string? ScanZoomJson(WallPanelInfo panel) => HistoricMode ? null : scan.Zoom(panel.Id);

    private string? ScanLensUrl(WallPanelInfo panel) => scan.LensUrl(panel.Id);
}
