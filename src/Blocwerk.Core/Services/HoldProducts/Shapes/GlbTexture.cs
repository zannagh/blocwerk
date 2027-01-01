// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using SkiaSharp;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>The model's picture, encoded anew from its pixels: nothing written along with it is kept.</summary>
internal static class GlbTexture
{
    public static byte[] Clean(JsonElement root, GlbAccessors accessors, int index)
    {
        var image = root.GetProperty("images")[index];
        if (image.TryGetProperty("uri", out _))
        {
            throw GlbContainer.Refused("The model has to be one file, with nothing kept elsewhere.");
        }

        using var data = SKData.CreateCopy(accessors.View(image.GetProperty("bufferView").GetInt32()).Span);
        using var codec = SKCodec.Create(data);
        if (codec is null
            || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp))
        {
            throw GlbContainer.Refused("The model's picture can't be read.");
        }

        // From the header, before the pixels get their memory.
        var edge = Math.Max(codec.Info.Width, codec.Info.Height);
        if (edge is <= 0 or > GlbLimits.MaxTextureEdge)
        {
            throw GlbContainer.Refused($"The model's picture can be at most {GlbLimits.MaxTextureEdge} pixels wide and high.");
        }

        using var bitmap = SKBitmap.Decode(data) ?? throw GlbContainer.Refused("The model's picture can't be read.");
        using var scaled = Scaled(bitmap, edge);
        using var pixels = SKImage.FromBitmap(scaled ?? bitmap);
        using var encoded = pixels.Encode(SKEncodedImageFormat.Jpeg, 85);
        return encoded.ToArray();
    }

    private static SKBitmap? Scaled(SKBitmap bitmap, int edge)
    {
        if (edge <= GlbLimits.StoredTextureEdge)
        {
            return null;
        }

        var factor = (double)GlbLimits.StoredTextureEdge / edge;
        var size = new SKImageInfo(
            Math.Max(1, (int)Math.Round(bitmap.Width * factor)), Math.Max(1, (int)Math.Round(bitmap.Height * factor)));
        return bitmap.Resize(size, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
            ?? throw GlbContainer.Refused("The model's picture can't be read.");
    }
}
