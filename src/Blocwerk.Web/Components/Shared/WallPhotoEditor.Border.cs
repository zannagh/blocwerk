// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>Creating and removing the wall's border.</summary>
public partial class WallPhotoEditor
{
    private async Task InitBorder()
    {
        BorderPoints.Clear();
        BorderPoints.AddRange(new[] {
            new ShapePoint { Dx = 0.05, Dy = 0.05 }, new ShapePoint { Dx = 0.35, Dy = 0.03 },
            new ShapePoint { Dx = 0.65, Dy = 0.03 }, new ShapePoint { Dx = 0.95, Dy = 0.05 },
            new ShapePoint { Dx = 0.95, Dy = 0.60 }, new ShapePoint { Dx = 0.85, Dy = 0.95 },
            new ShapePoint { Dx = 0.15, Dy = 0.95 }, new ShapePoint { Dx = 0.05, Dy = 0.60 },
        });
        _showBorder = true;
        await OnBorderChanged.InvokeAsync(BorderPoints);
    }

    private async Task ClearBorder() { BorderPoints.Clear(); await OnBorderChanged.InvokeAsync(BorderPoints); }
}
