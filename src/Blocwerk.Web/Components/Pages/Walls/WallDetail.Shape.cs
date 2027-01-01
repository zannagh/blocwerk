// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The wall's fallback angle and border, saved as the shape card and the editor give them.
/// </summary>
public partial class WallDetail
{
    private void OnWallAngleInput(ChangeEventArgs e)
    {
        if (_wall != null && int.TryParse(e.Value?.ToString(), out var angle))
        {
            _wall.Angle = Math.Clamp(angle, WallAngleRange.Min, WallAngleRange.Max);
        }
    }

    private async Task SaveWallAngle()
    {
        if (_wall == null)
        {
            return;
        }

        await WallService.UpdateWallAsync(_wall.Id, _wall.Name, _wall.Description, _wall.Angle);
        await ShowToast($"Fallback angle set to {_wall.Angle}°");
    }

    private async Task OnBorderChanged(List<ShapePoint> points)
    {
        await WallService.SetBorderPointsAsync(WallId, points);
    }
}
