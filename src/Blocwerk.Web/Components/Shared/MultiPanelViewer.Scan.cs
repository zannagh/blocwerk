// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.ScanView;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The scan imagery behind the photo: only for a panel whose current photo has it, and who may see it.</summary>
public partial class MultiPanelViewer
{
    private static readonly JsonSerializerOptions ScanJson = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<Guid, string> scanZoomByPanel = [];
    private readonly HashSet<Guid> scanLensPanels = [];

    [Inject]
    private IScanViewService ScanViews { get; set; } = null!;

    [Inject]
    private ILogger<MultiPanelViewer> Logger { get; set; } = null!;

    private async Task LoadScanViewAsync()
    {
        // A share link and an old generation never show it, so they do not ask.
        if (HistoricMode || !string.IsNullOrEmpty(ShareToken))
        {
            return;
        }

        try
        {
            var view = await ScanViews.GetAsync(WallId);
            foreach (var panel in view?.Panels ?? [])
            {
                if (view?.Mesh is not null && panel.Camera is not null)
                {
                    scanLensPanels.Add(panel.PanelId);
                }

                scanZoomByPanel[panel.PanelId] = JsonSerializer.Serialize(
                    new
                    {
                        Base = $"/api/walls/{WallId}/a/",
                        panel.PhotoSha,
                        panel.Width,
                        panel.Height,
                        panel.Tile,
                        panel.Fade,
                        panel.Levels,
                        panel.Crop,
                    },
                    ScanJson);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // An extra: the plain photo is the viewer without it.
            Logger.LogWarning(ex, "Could not read the scan imagery of wall {WallId}", WallId);
        }
    }

    private string? ScanZoomJson(WallPanelInfo panel) => HistoricMode ? null : scanZoomByPanel.GetValueOrDefault(panel.Id);

    /// <summary>The route the 3D magnifier reads; null where the panel has no camera or the wall no mesh.</summary>
    private string? ScanLensUrl(WallPanelInfo panel) => scanLensPanels.Contains(panel.Id) ? $"/api/walls/{WallId}/scan-view" : null;
}
