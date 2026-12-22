// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Components.Forms;
using SkiaSharp;

namespace Blocwerk.Web.Components.Pages.Walls;

internal static class BrowserWallPhoto
{
    private const int MaxBytes = 10 * 1024 * 1024;

    internal static async Task<(byte[] Bytes, string Type)> ReadAsync(IBrowserFile file, ICapturePhotoConverter converter)
    {
        if (file.Size > MaxBytes)
        {
            throw new UserFacingException("Choose a photo of 10 MB or less.");
        }

        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var ct = deadline.Token;
        using var stream = file.OpenReadStream(MaxBytes, ct);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct).WaitAsync(ct);
        if (buffer.Length != file.Size)
        {
            throw new UserFacingException("The upload was interrupted. Choose the photo again.");
        }

        var bytes = buffer.ToArray();
        var kind = CapturePhotoFormat.Sniff(bytes);
        if (kind == CapturePhotoKind.Heic)
        {
            if (WallPhotoIntake.HeicRefusal(bytes) is { } refusal)
            {
                throw new UserFacingException(refusal);
            }

            bytes = await WallPhotoIntake.ToJpegAsync(bytes, converter, ct).WaitAsync(ct)
                ?? throw new UserFacingException("This photo could not be converted. Export it as JPEG and try again.");
            kind = CapturePhotoKind.Jpeg;
        }

        var type = kind switch
        {
            CapturePhotoKind.Jpeg => "image/jpeg",
            CapturePhotoKind.Png => "image/png",
            _ when WebpMetadataStripper.IsWebp(bytes) => "image/webp",
            _ => throw new UserFacingException("Choose a JPEG, PNG, WebP or HEIC photo."),
        };
        return (Validate(bytes, type), type);
    }

    private static byte[] Validate(byte[] bytes, string type)
    {
        if (GalleryImageCheck.Refusal(bytes, type) is { } refusal)
        {
            throw new UserFacingException(refusal.Message);
        }

        try
        {
            bytes = StoredPhotoSanitizer.Sanitize(bytes);
        }
        catch (InvalidOperationException ex)
        {
            throw new UserFacingException(StoredPhotoSanitizer.DamagedMessage, ex);
        }

        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data) ?? throw new UserFacingException(StoredPhotoSanitizer.DamagedMessage);
        using var bitmap = new SKBitmap(codec.Info.Width, codec.Info.Height);
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
        {
            throw new UserFacingException(StoredPhotoSanitizer.DamagedMessage);
        }

        return bytes;
    }
}
