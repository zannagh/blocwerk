// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Services.ScanView;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// What a wall's scan zoom layers read (data-bw-scan, scan-zoom.js), per panel, for every view that draws a panel
/// photo: only for a panel whose current photo has scan imagery, and only for who may see it.
/// </summary>
internal sealed class ScanZoomSources
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<Guid, string> zoomByPanel = [];
    private readonly HashSet<Guid> lensPanels = [];
    private Guid wallId;

    public static ScanZoomSources None { get; } = new();

    /// <summary>Reads the wall's scan imagery; a failure is logged and leaves the plain photos.</summary>
    public static async Task<ScanZoomSources> LoadAsync(IScanViewService scanViews, Guid wallId, ILogger logger, bool publicGuest = false)
    {
        try
        {
            return From(wallId, publicGuest ? await scanViews.GetPublicAsync(wallId) : await scanViews.GetAsync(wallId));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // An extra: the plain photo is the view without it.
            logger.LogWarning(ex, "Could not read the scan imagery of wall {WallId}", wallId);
            return None;
        }
    }

    /// <summary>The panel's data-bw-scan value, or null without scan imagery.</summary>
    public string? Zoom(Guid panelId) => zoomByPanel.GetValueOrDefault(panelId);

    /// <summary>The route the 3D magnifier reads; null where the panel has no camera or the wall no mesh.</summary>
    public string? LensUrl(Guid panelId) => lensPanels.Contains(panelId) ? $"/api/walls/{wallId}/scan-view" : null;

    private static ScanZoomSources From(Guid wallId, ScanViewDocument? view)
    {
        var sources = new ScanZoomSources { wallId = wallId };
        foreach (var panel in view?.Panels ?? [])
        {
            if (view?.Mesh is not null && panel.Camera is not null)
            {
                sources.lensPanels.Add(panel.PanelId);
            }

            sources.zoomByPanel[panel.PanelId] = JsonSerializer.Serialize(
                new
                {
                    Base = $"/api/walls/{wallId}/a/",
                    panel.PhotoSha,
                    panel.Width,
                    panel.Height,
                    panel.Tile,
                    panel.Fade,
                    panel.Levels,
                    panel.Crop,
                },
                Json);
        }

        return sources;
    }
}
