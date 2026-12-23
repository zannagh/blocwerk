// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <content>
/// The photo's box has its final size in the first HTML. The script measures it only once the page is live and the photo
/// is there; until then the box would be narrower on a wide screen, and everything below it would move.
/// </content>
public partial class BoulderDetail
{
    private double? _photoAspect;

    [Inject]
    private IPhotoShapeReader PhotoShapes { get; set; } = null!;

    // On the slot around the photo, never on the viewport: the script writes that one's style, and Blazor would wipe it.
    private string? PhotoShapeStyle => _photoAspect is { } aspect
        ? $"--photo-aspect:{aspect.ToString("0.#####", CultureInfo.InvariantCulture)}"
        : null;

    private async Task LoadPhotoShapeAsync()
    {
        _photoAspect = null;

        // The panel the viewer opens on. Somebody with a share link is given no panels and sees the wall's one photo.
        // The old single photo of an earlier generation is not in a panel or wall row.
        var start = _livePanels.FirstOrDefault(p => p.Col == _startPanelCol && p.Row == _startPanelRow) ?? _livePanels.FirstOrDefault();
        if (_boulder is null || (start is null && _showHistoric))
        {
            return;
        }

        try
        {
            var shapes = GuestPage?.PhotoAspects ?? await PhotoShapes.AspectsAsync(WallId, start is null ? [] : [start.Id]);
            if (shapes.TryGetValue(start?.Id ?? WallId, out var aspect))
            {
                _photoAspect = start is null ? aspect * FrameAspect : aspect;
            }
        }
        catch (Exception ex)
        {
            // The box is then sized by the script alone.
            Logger.LogWarning(ex, "Could not read the photo shape of wall {WallId}", WallId);
        }
    }

    // How much wider the framed region is than the whole photo, relative to its height (as bwViewport.fitBox computes it).
    private double FrameAspect => _frame is [var left, var top, var right, var bottom] && right - left > 0.001 && bottom - top > 0.001
        ? (right - left) / (bottom - top)
        : 1;
}
