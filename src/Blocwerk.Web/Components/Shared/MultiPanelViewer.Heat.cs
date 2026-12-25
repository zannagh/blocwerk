// <copyright file="MultiPanelViewer.Heat.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using System.Text.Json;
using Blocwerk.Core.Services;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The usage heat map half of the panel viewer: its state and the canvas paint call.</summary>
public partial class MultiPanelViewer
{
    private bool _heatOn;
    private bool _showCounts;

    // What the canvas was last painted for, so a render that changes nothing does not repaint it.
    private string? _heatPaintedKey;

    /// <summary>The busiest hold on the whole wall, so every panel shares one colour scale.</summary>
    private int HeatMax => UsageCounts is { Count: > 0 } ? UsageCounts.Values.Max() : 0;

    private void ToggleHeat()
    {
        _heatOn = !_heatOn;
        _showCounts = false;
        _heatPaintedKey = null;
    }

    private void ToggleCounts() => _showCounts = !_showCounts;

    private int UsageCount(Guid holdId) =>
        UsageCounts is not null && UsageCounts.TryGetValue(holdId, out var count) ? count : 0;

    /// <summary>
    /// Whether the overlay shows the hold (PanelHoldOverlay). One that the last update did not find has no colour in the cloud
    /// and no number while it is hidden, as in the wall editor.
    /// </summary>
    private bool IsDrawn(PanelHold hold) => !hold.Kept || ShowKeptHolds || HighlightedHoldIds?.Contains(hold.Id) == true;

    private async Task PaintHeatAsync()
    {
        if (!_heatOn || _panel is null || UsageCounts is null)
        {
            _heatPaintedKey = null;
            return;
        }

        // Compared as a whole: after a reload the numbers can be others while the holds and the maximum are the same.
        var points = _holds
            .Where(h => UsageCount(h.Id) > 0 && IsDrawn(h))
            .Select(h => new WallHeatPoint(h.X, h.Y, h.Radius, UsageCount(h.Id)))
            .ToList();
        var key = $"{_panel.Id}:{HeatMax}:{JsonSerializer.Serialize(points)}";
        if (key == _heatPaintedKey)
        {
            return;
        }

        _heatPaintedKey = key;
        await JS.InvokeVoidAsync("bwHeat.render", _viewportRef, points, HeatMax);
    }
}
