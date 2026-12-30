// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Recognition.Pull;
using SkiaSharp;

namespace Blocwerk.Core.Tests.PullProposals;

/// <summary>
/// The model's input, against what its reference (Python) cut from the same pictures. Both are drawn: one hold whose square
/// reaches over the photo's edge, and one with a hole.
/// </summary>
public sealed class PullPatchTests
{
    [Theory]
    [InlineData("6-drawn-edge")]
    [InlineData("7-drawn-ring")]
    public void ThePatch_IsTheReferences(string example)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "PullProposals", "Examples", example);
        using var outline = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "outline.json")));
        using var expected = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "expected.json")));
        var ring = Ring(outline.RootElement.GetProperty("outer"));
        var holes = outline.RootElement.GetProperty("holes").EnumerateArray().Select(Ring).ToList();

        var (left, top, side) = PullPatch.Square(ring);
        var square = expected.RootElement.GetProperty("square");
        Assert.Equal(square.GetProperty("left").GetDouble(), left, 6);
        Assert.Equal(square.GetProperty("top").GetDouble(), top, 6);
        Assert.Equal(square.GetProperty("side").GetDouble(), side, 6);

        var photo = PullPhoto.TryOpen(File.ReadAllBytes(Path.Combine(folder, "photo.png")))!;
        var patch = new byte[PullPatch.Length];
        PullPatch.Cut(photo, ring, holes, patch);

        using var colors = SKBitmap.Decode(Path.Combine(folder, "patch-rgb.png"));
        using var mask = SKBitmap.Decode(Path.Combine(folder, "patch-outline.png"));
        var (worstColor, worstMask) = (0, 0);
        for (var y = 0; y < PullPatch.Side; y++)
        {
            for (var x = 0; x < PullPatch.Side; x++)
            {
                var (want, at) = (colors.GetPixel(x, y), (y * PullPatch.Side) + x);
                worstColor = Math.Max(worstColor, Math.Abs(want.Red - patch[at]));
                worstColor = Math.Max(worstColor, Math.Abs(want.Green - patch[(PullPatch.Length / 4) + at]));
                worstColor = Math.Max(worstColor, Math.Abs(want.Blue - patch[(PullPatch.Length / 2) + at]));
                worstMask = Math.Max(worstMask, Math.Abs(mask.GetPixel(x, y).Red - patch[(PullPatch.Length / 4 * 3) + at]));
            }
        }

        Assert.InRange(worstColor, 0, 1);
        Assert.Equal(0, worstMask);
    }

    [Fact]
    public void ATinyHold_IsSeenWithItsSurroundings() =>
        Assert.Equal((28.0, 28.0, 144.0), PullPatch.Square([(98, 98), (102, 98), (102, 102), (98, 102)]));

    private static List<(double X, double Y)> Ring(JsonElement points) =>
        [.. points.EnumerateArray().Select(p => (p[0].GetDouble(), p[1].GetDouble()))];
}
