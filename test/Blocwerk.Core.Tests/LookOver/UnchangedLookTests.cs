// <copyright file="UnchangedLookTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.LookOver;
using SkiaSharp;

namespace Blocwerk.Core.Tests.LookOver;

/// <summary>
/// The picture check behind "holds that look unchanged", on drawn photos: a textured wall with one round, shaded hold
/// in the middle. The same hold, a little shifted or in other light, looks unchanged; another colour, bare wall
/// where the hold was, or a hold far off the spot does not.
/// </summary>
public class UnchangedLookTests
{
    private const int Side = 400;
    private const double Radius = 30;
    private static readonly SKColor Red = new(200, 50, 50);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(4, -3)]
    public void TheSameHold_ALittleShifted_LooksUnchanged(double dx, double dy)
    {
        using var before = Wall(1, 0, 0, Red);
        using var now = Wall(1, dx, dy, Red);

        var verdict = Compare(before, now);

        Assert.True(verdict.Unchanged, verdict.ToString());
        Assert.InRange(verdict.Shift, 0, 0.25);
    }

    [Fact]
    public void TheSameHold_InDimmerLight_LooksUnchanged()
    {
        using var before = Wall(1, 0, 0, Red);
        using var now = Wall(1, 0, 0, Red, light: 0.7);

        Assert.True(Compare(before, now).Unchanged, Compare(before, now).ToString());
    }

    [Theory]
    [InlineData(60, 120, 60)]
    [InlineData(40, 40, 40)]
    [InlineData(60, 60, 200)]
    public void AHoldOfAnotherColour_DoesNotLookUnchanged(byte r, byte g, byte b)
    {
        using var before = Wall(1, 0, 0, Red);
        using var now = Wall(1, 0, 0, new SKColor(r, g, b));

        var verdict = Compare(before, now);

        Assert.False(verdict.Unchanged, verdict.ToString());
    }

    [Fact]
    public void BareWallWhereTheHoldWas_DoesNotLookUnchanged()
    {
        using var before = Wall(1, 0, 0, Red);
        using var now = Wall(1, 0, 0, null);

        var verdict = Compare(before, now);

        Assert.False(verdict.Unchanged, verdict.ToString());
    }

    [Fact]
    public void TheSameHold_FarOffTheSpot_DoesNotLookUnchanged()
    {
        using var before = Wall(1, 0, 0, Red);
        using var now = Wall(1, 20, 0, Red);

        var verdict = Compare(before, now);

        Assert.False(verdict.Unchanged, verdict.ToString());
    }

    private static LookVerdict Compare(SKBitmap before, SKBitmap now) =>
        UnchangedLook.Compare(before, (Side / 2.0, Side / 2.0), Radius, now, (Side / 2.0, Side / 2.0), 1, null);

    /// <summary>A grey wall of overlapping waves, moved by (dx, dy), with a shaded round hold in the middle of it (or none).</summary>
    private static SKBitmap Wall(int seed, double dx, double dy, SKColor? hold, double light = 1)
    {
        var random = new Random(seed);
        var waves = Enumerable.Range(0, 8)
            .Select(_ => (Fx: 0.02 + (random.NextDouble() * 0.1), Fy: 0.02 + (random.NextDouble() * 0.1), Phase: random.NextDouble() * 6.28))
            .ToList();
        var bitmap = new SKBitmap(Side, Side, SKColorType.Rgba8888, SKAlphaType.Premul);
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                var (u, v) = (x - dx, y - dy);
                var texture = waves.Sum(w => Math.Sin((w.Fx * u) + (w.Fy * v) + w.Phase)) / waves.Count;
                var inside = hold is not null && Math.Sqrt(Math.Pow(u - (Side / 2.0), 2) + Math.Pow(v - (Side / 2.0), 2)) <= Radius;
                var shade = inside ? 0.75 + (0.25 * Math.Sin((u * 0.3) + (v * 0.2))) : 0;
                var (r, g, b) = inside
                    ? (hold!.Value.Red * shade, hold.Value.Green * shade, hold.Value.Blue * shade)
                    : (140 + (60 * texture), 135 + (60 * texture), 130 + (60 * texture));
                bitmap.SetPixel(x, y, new SKColor(Byte(r * light), Byte(g * light), Byte(b * light)));
            }
        }

        return bitmap;
    }

    private static byte Byte(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
}
