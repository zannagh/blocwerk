// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using SkiaSharp;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// A wall whose panel photo has a sharp picture from a scan (editor-sharp-picture.spec): the photo is soft, the one tile
/// shows the same shapes crisp, so which of the two is on the screen can be seen. Three holds, one in the middle. It has
/// no scan mesh, so no magnifier in 3D.
/// </summary>
internal static class SeedSharpPicture
{
    private const int Width = 2048;
    private const int Height = 1536;
    private static readonly (double X, double Y)[] Spots = [(0.5, 0.5), (0.3, 0.35), (0.7, 0.65)];

    public static async Task<Wall> AddAsync(BlocwerkDbContext db, ICaptureFileStore files, User owner)
    {
        var wall = new Wall { Name = "Sharp picture", OwnerId = owner.Id };
        var photo = Picture(sharp: false);
        var panel = new WallPanel { WallId = wall.Id, Col = 0, Row = 0, Photo = photo, PhotoContentType = "image/jpeg" };
        wall.CurrentGeneration = panel.Generation;
        db.AddRange(wall, panel, new WallMember { WallId = wall.Id, UserId = owner.Id, Role = WallRole.Admin });
        db.Holds.AddRange(Spots.Select(h => new Hold
        {
            WallId = wall.Id, WallPanelId = panel.Id, Generation = panel.Generation, X = h.X, Y = h.Y, Radius = 0.04,
        }));
        await AddScanAsync(db, files, panel.Id, ContentHash.Of(photo));
        return wall;
    }

    private static async Task AddScanAsync(BlocwerkDbContext db, ICaptureFileStore files, Guid panelId, byte[] photoSha)
    {
        var zoom = new WallScanZoom
        {
            PanelId = panelId, PhotoSha256 = photoSha, Width = Width, Height = Height, TileSize = Width, FadeFrom = 1.5, FadeTo = 3,
        };
        var tile = Picture(sharp: true);
        db.WallScanZooms.Add(zoom);
        db.WallScanFiles.Add(new WallScanFile
        {
            Kind = WallScanFileKind.Tile, ZoomId = zoom.Id, Level = 1, ContentType = "image/jpeg",
            StoredPath = await files.SaveAsync(tile, ".jpg", default), SizeBytes = tile.Length, Sha256 = ContentHash.Of(tile),
        });
    }

    private static byte[] Picture(bool sharp)
    {
        using var bitmap = new SKBitmap(Width, Height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(new SKColor(176, 150, 118));
            using var soft = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 14);
            using var paint = new SKPaint { IsAntialias = true, MaskFilter = sharp ? null : soft };
            Draw(canvas, paint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 85);
        return data.ToArray();
    }

    private static void Draw(SKCanvas canvas, SKPaint paint)
    {
        paint.Color = new SKColor(120, 98, 74);
        for (var x = 0; x < Width; x += 48)
        {
            canvas.DrawRect(x, 0, 6, Height, paint);
        }

        for (var y = 0; y < Height; y += 48)
        {
            canvas.DrawRect(0, y, Width, 6, paint);
        }

        foreach (var (x, y) in Spots)
        {
            paint.Color = new SKColor(40, 90, 190);
            canvas.DrawCircle((float)(x * Width), (float)(y * Height), 66, paint);
            paint.Color = new SKColor(235, 235, 235);
            canvas.DrawCircle((float)(x * Width), (float)(y * Height), 18, paint);
        }
    }
}
