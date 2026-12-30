// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Recognition.Pull;
using Blocwerk.Core.Services;
using SkiaSharp;

namespace Blocwerk.Core.Tests.PullProposals;

/// <summary>A photo that lies turned in its file is read as if it stood upright, pixel by pixel as the app turns photos elsewhere.</summary>
public sealed class PullPhotoTests
{
    [Theory]
    [InlineData(SKEncodedOrigin.TopLeft)]
    [InlineData(SKEncodedOrigin.TopRight)]
    [InlineData(SKEncodedOrigin.BottomRight)]
    [InlineData(SKEncodedOrigin.BottomLeft)]
    [InlineData(SKEncodedOrigin.LeftTop)]
    [InlineData(SKEncodedOrigin.RightTop)]
    [InlineData(SKEncodedOrigin.RightBottom)]
    [InlineData(SKEncodedOrigin.LeftBottom)]
    public void EveryPixel_IsWhereItStandsUpright(SKEncodedOrigin origin)
    {
        const int width = 5, height = 3;
        using var stored = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        var pixels = new byte[4 * width * height];
        for (var i = 0; i < width * height; i++)
        {
            var color = new SKColor((byte)(i * 10), (byte)(200 - i), (byte)(i * 3));
            stored.SetPixel(i % width, i / width, color);
            (pixels[4 * i], pixels[(4 * i) + 1], pixels[(4 * i) + 2], pixels[(4 * i) + 3]) = (color.Red, color.Green, color.Blue, 255);
        }

        using var turned = ImageRendition.Reorient(stored, origin);
        var upright = turned ?? stored;
        var photo = new PullPhoto(width, height, pixels, origin);

        Assert.Equal((upright.Width, upright.Height), (photo.Width, photo.Height));
        for (var y = 0; y < photo.Height; y++)
        {
            for (var x = 0; x < photo.Width; x++)
            {
                var want = upright.GetPixel(x, y);
                Assert.Equal((want.Red, want.Green, want.Blue), (photo.At(x, y, 0), photo.At(x, y, 1), photo.At(x, y, 2)));
            }
        }

        Assert.Equal(photo.At(photo.Width - 1, 0, 0), photo.At(photo.Width + 7, -4, 0));
    }

    [Fact]
    public void WhatIsNoPhoto_IsNone() => Assert.Null(PullPhoto.TryOpen([1, 2, 3, 4]));
}
