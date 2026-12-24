// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.ScanView;

/// <summary>Whether the whole tile fits inside the photo shown to a public visitor or on the wall's tablet.</summary>
internal static class PublicScanTiles
{
    public static bool Fits(WallScanFile tile, WallScanZoom zoom, double[]? crop)
    {
        if (crop is null)
        {
            return true;
        }

        if (tile.Level <= 0 || tile.Col < 0 || tile.Row < 0 || zoom.TileSize <= 0 || zoom.Width <= 0 || zoom.Height <= 0)
        {
            return false;
        }

        // Use the same grid as scan-zoom.js. At the photo edges the tiles end at the image boundary.
        // Compare in level pixels, rounding crop edges inward so a crossing tile cannot be admitted.
        var left = (long)tile.Col * zoom.TileSize;
        var top = (long)tile.Row * zoom.TileSize;
        var width = (long)zoom.Width * tile.Level;
        var height = (long)zoom.Height * tile.Level;
        return left < width && top < height
            && left >= Math.Ceiling(crop[0] * width)
            && top >= Math.Ceiling(crop[1] * height)
            && Math.Min(left + zoom.TileSize, width) <= Math.Floor((crop[0] + crop[2]) * width)
            && Math.Min(top + zoom.TileSize, height) <= Math.Floor((crop[1] + crop[3]) * height);
    }
}
