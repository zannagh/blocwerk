// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Helpers;
using SkiaSharp;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// Turns an upload into what is stored. The type is read from the bytes, and the size from the header, before a pixel
/// is decoded. What is stored is drawn again from the pixels: upright, in sRGB, and with no metadata of any kind.
/// </summary>
public sealed class TrainingImageIntake(BlocwerkSettings settings, ICapturePhotoConverter? converter = null)
{
    public const int PreviewEdge = 4096;
    private const int ImageQuality = 95;
    private const int PreviewQuality = 88;
    private const string Unreadable = "The photo could not be read. It may be damaged.";

    public async Task<TrainingPreparedImage> PrepareAsync(byte[] upload, CancellationToken ct)
    {
        var (bytes, converted) = await AsDecodableAsync(upload, ct);
        using var upright = DecodeUpright(bytes, converted);
        var image = Jpeg(upright, ImageQuality);
        using var small = Scaled(upright, PreviewEdge);
        var preview = Jpeg(small ?? upright, PreviewQuality);
        var (hash, mirrored) = PerceptualHash.Of(small ?? upright);
        return new TrainingPreparedImage(
            image,
            preview,
            upright.Width,
            upright.Height,
            Convert.ToHexStringLower(SHA256.HashData(image)),
            hash,
            mirrored,
            CaptureFrameSharpness.Score(preview));
    }

    // JPEG, PNG and WebP as they are; HEIC through the converter, its declared size checked first.
    private async Task<(byte[] Bytes, bool Converted)> AsDecodableAsync(byte[] upload, CancellationToken ct)
    {
        var kind = CapturePhotoFormat.Sniff(upload);
        if (kind is CapturePhotoKind.Jpeg or CapturePhotoKind.Png || WebpMetadataStripper.IsWebp(upload))
        {
            return (upload, false);
        }

        if (kind != CapturePhotoKind.Heic)
        {
            throw new TrainingRefusedException("Only JPEG, PNG, WebP and HEIC photos can be used.");
        }

        var declared = HeicHeader.LargestImage(upload) ?? throw new TrainingRefusedException(Unreadable);
        EnsureSize(declared.Width, declared.Height);
        if (converter is null)
        {
            throw new TrainingRefusedException("This server cannot read HEIC. Send the photo as JPEG.");
        }

        try
        {
            return (await converter.ToJpegAsync(upload, ct), true);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or InvalidOperationException)
        {
            throw new TrainingRefusedException("The HEIC photo could not be converted. Send it as JPEG.");
        }
    }

    private SKBitmap DecodeUpright(byte[] bytes, bool converted)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data) ?? throw new TrainingRefusedException(Unreadable);
        EnsureSize(codec.Info.Width, codec.Info.Height);

        // Any format's own orientation tag counts (JPEG, and the EXIF a PNG or WebP may carry). The converter already
        // turned a HEIC upright, and its JPEG may still carry the old tag: that one is not applied a second time.
        var origin = converted ? SKEncodedOrigin.TopLeft : codec.EncodedOrigin;
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());
        var decoded = new SKBitmap(info);
        if (codec.GetPixels(info, decoded.GetPixels()) != SKCodecResult.Success)
        {
            decoded.Dispose();
            throw new TrainingRefusedException(Unreadable);
        }

        SKBitmap? upright = null;
        try
        {
            if (codec.Info.AlphaType != SKAlphaType.Opaque)
            {
                FlattenOnWhite(decoded);
            }

            upright = Services.ImageRendition.Reorient(decoded, origin) ?? decoded;
            return upright;
        }
        finally
        {
            // Not when it is the picture handed on; also when flattening or turning failed.
            if (!ReferenceEquals(upright, decoded))
            {
                decoded.Dispose();
            }
        }
    }

    private void EnsureSize(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            throw new TrainingRefusedException(Unreadable);
        }

        if (ImagePixelLimit.IsTooLarge(width, height))
        {
            throw new TrainingRefusedException($"The photo has more than {ImagePixelLimit.MaxPixels / 1_000_000} megapixels.");
        }

        if (Math.Min(width, height) < settings.Training.MinShortSide)
        {
            throw new TrainingRefusedException($"The photo is too small: its short side must be at least {settings.Training.MinShortSide} pixels.");
        }
    }

    private static void FlattenOnWhite(SKBitmap bitmap)
    {
        using var canvas = new SKCanvas(bitmap);
        canvas.DrawColor(SKColors.White, SKBlendMode.DstOver);
        canvas.Flush();
    }

    private static SKBitmap? Scaled(SKBitmap source, int edge)
    {
        var scale = edge / (double)Math.Max(source.Width, source.Height);
        if (scale >= 1)
        {
            return null;
        }

        var info = new SKImageInfo(
            Math.Max(1, (int)Math.Round(source.Width * scale)),
            Math.Max(1, (int)Math.Round(source.Height * scale)),
            source.ColorType,
            source.AlphaType,
            source.ColorSpace);
        var target = new SKBitmap(info);
        using var pixmap = target.PeekPixels();
        using var image = SKImage.FromBitmap(source);
        image.ScalePixels(pixmap, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return target;
    }

    private static byte[] Jpeg(SKBitmap bitmap, int quality)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality)
            ?? throw new TrainingRefusedException(Unreadable);
        return ImageMetadataStripper.Strip(data.ToArray());
    }
}
