// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Holds.Colors;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Recognition.Live;

/// <summary>
/// The colour of each traced hold for the preview, read from the photo as the stored colours are. A small copy of the photo stays
/// decoded while the attempt runs: the whole one can take 400 MB. Only for show: when a colour cannot be read, the recognition goes on without colours.
/// </summary>
internal sealed class LiveHoldColors(byte[] photo, ILogger? logger) : IDisposable
{
    /// <summary>The copy's width in pixels: enough for the colour of a small hold.</summary>
    private const int CopyWidth = 2048;

    private HoldPhotoPixels? pixels;
    private bool opened;
    private bool broken;

    /// <summary>The palette key of the hold inside <paramref name="outline"/>, or null when it is not clear.</summary>
    public string? Of(HoldOutlineResult outline)
    {
        if (broken || outline.ShapePoints is not { Count: >= 3 } shape)
        {
            return null;
        }

        try
        {
            if (!opened)
            {
                opened = true;
                pixels = HoldPhotoPixels.TryOpen(ImageRendition.Render(photo, CopyWidth)?.Bytes ?? photo);
            }

            var hold = new Hold { X = outline.AnchorX, Y = outline.AnchorY, ShapePoints = shape, ShapeHoles = outline.ShapeHoles };
            return pixels is null ? null : HoldColorSampler.Estimate(hold, pixels.Width, pixels.Height, pixels.At).Color;
        }
        catch (Exception ex)
        {
            broken = true;
            logger?.LogWarning(ex, "The live preview goes on without colours");
            return null;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        broken = true;
        pixels?.Dispose();
    }
}
