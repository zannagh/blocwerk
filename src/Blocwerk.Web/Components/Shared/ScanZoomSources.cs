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
    private readonly Dictionary<Guid, string?> shownByPanel = [];
    private Guid wallId;

    public static ScanZoomSources None { get; } = new();

    /// <summary>Reads the wall's scan imagery; a failure is logged and leaves the plain photos.</summary>
    public static async Task<ScanZoomSources> LoadAsync(IScanViewService scanViews, Guid wallId, ILogger logger, bool publicGuest = false) =>
        await TryLoadAsync(scanViews, wallId, logger, publicGuest) ?? None;

    /// <summary>As <see cref="LoadAsync"/>, but null for a failed read, so that the caller can try again.</summary>
    public static async Task<ScanZoomSources?> TryLoadAsync(IScanViewService scanViews, Guid wallId, ILogger logger, bool publicGuest = false)
    {
        try
        {
            return From(wallId, publicGuest ? await scanViews.GetPublicAsync(wallId) : await scanViews.GetAsync(wallId));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // An extra: the plain photo is the view without it.
            logger.LogWarning(ex, "Could not read the scan imagery of wall {WallId}", wallId);
            return null;
        }
    }

    /// <summary>The panel's data-bw-scan value, or null without scan imagery.</summary>
    public string? Zoom(Guid panelId) => zoomByPanel.GetValueOrDefault(panelId);

    /// <summary>The same, but only when the tiles were read for the photo with the hash <paramref name="shownSha"/>.</summary>
    public string? Zoom(Guid panelId, string shownSha) => IsFor(panelId, shownSha) ? Zoom(panelId) : null;

    /// <summary>Whether these were read for another wall, or for another photo of the panel than the one with this hash.</summary>
    public bool IsStale(Guid wall, Guid panelId, string shownSha) =>
        wall != wallId || (zoomByPanel.ContainsKey(panelId) && !IsFor(panelId, shownSha));

    private bool IsFor(Guid panelId, string shownSha) =>
        string.Equals(shownByPanel.GetValueOrDefault(panelId), shownSha, StringComparison.OrdinalIgnoreCase);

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

            sources.shownByPanel[panel.PanelId] = panel.ShownPhotoSha;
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
