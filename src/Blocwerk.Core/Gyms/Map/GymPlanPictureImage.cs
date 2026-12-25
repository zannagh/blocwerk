// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using SkiaSharp;

namespace Blocwerk.Core.Gyms.Map;

/// <summary>
/// Turns an upload into the picture that is stored: the type is read from the bytes and the size from the header before a
/// pixel is decoded, and what is stored is drawn again from the pixels, so no metadata (a place) comes along.
/// </summary>
internal static class GymPlanPictureImage
{
    public const string ContentType = "image/jpeg";
    public const int MaxEdge = 2400;
    public const string UnreadableMessage = "This file is not a picture that can be read. Use a JPEG, PNG, WebP or HEIC.";
    private const int Quality = 85;

    public static async Task<byte[]> PrepareAsync(byte[] upload, ICapturePhotoConverter? converter, CancellationToken ct)
    {
        var kind = CapturePhotoFormat.Sniff(upload);
        if (kind is CapturePhotoKind.Jpeg or CapturePhotoKind.Png || WebpMetadataStripper.IsWebp(upload))
        {
            return Redraw(upload, converted: false);
        }

        // HEIC, an iPhone's default, as for wall photos: its declared size is checked before it is converted.
        if (kind != CapturePhotoKind.Heic || converter is null
            || HeicHeader.LargestImage(upload) is not { } size || ImagePixelLimit.IsTooLarge(size.Width, size.Height))
        {
            throw new UserFacingException(UnreadableMessage);
        }

        try
        {
            return Redraw(await converter.ToJpegAsync(upload, ct), converted: true);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or InvalidOperationException)
        {
            throw new UserFacingException(UnreadableMessage, ex);
        }
    }

    private static byte[] Redraw(byte[] bytes, bool converted)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0 || ImagePixelLimit.IsTooLarge(codec.Info.Width, codec.Info.Height))
        {
            throw new UserFacingException(UnreadableMessage);
        }

        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());
        using var decoded = new SKBitmap(info);
        if (codec.GetPixels(info, decoded.GetPixels()) != SKCodecResult.Success)
        {
            throw new UserFacingException(UnreadableMessage);
        }

        // The converter has turned its JPEG already, whatever tag it still carries.
        using var turned = ImageRendition.Reorient(decoded, converted ? SKEncodedOrigin.TopLeft : codec.EncodedOrigin);
        return Jpeg(turned ?? decoded);
    }

    // On white, for a plan drawn on nothing, and no longer than the longest edge.
    private static byte[] Jpeg(SKBitmap source)
    {
        var scale = Math.Min(1, MaxEdge / (double)Math.Max(source.Width, source.Height));
        var (width, height) = (Math.Max(1, (int)Math.Round(source.Width * scale)), Math.Max(1, (int)Math.Round(source.Height * scale)));
        using var target = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(target))
        using (var image = SKImage.FromBitmap(source))
        {
            canvas.Clear(SKColors.White);
            canvas.DrawImage(image, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }

        using var drawn = SKImage.FromBitmap(target);
        using var encoded = drawn.Encode(SKEncodedImageFormat.Jpeg, Quality) ?? throw new UserFacingException(UnreadableMessage);
        return ImageMetadataStripper.Strip(encoded.ToArray());
    }
}
