// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Recognition.Live;

namespace Blocwerk.Core.Tests.LiveRecognition;

/// <summary>The cut of a watched photo's outlines: small parts that cost no extra window and lose no large hold.</summary>
public sealed class OutlinePartsTests
{
    private const int Width = 4032;
    private const int Height = 3024;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void EveryHoldIsInOnePart_AndNoWindowIsEmbeddedTwice(int seed)
    {
        var seeds = Wall(seed, 700);
        var boxes = Boxes(seeds);

        var parts = OutlineParts.Plan(seeds, Width, Height);

        Assert.True(parts.Count >= 5, $"{parts.Count} parts");
        Assert.Equal(Enumerable.Range(0, seeds.Count), parts.SelectMany(p => p).Order());
        Assert.All(parts, p => Assert.Equal(p.Order(), p));
        var whole = OutlineWindows.Plan(boxes, Enumerable.Range(0, seeds.Count), Width, Height).Select(Name).Order();
        var cut = parts.SelectMany(p => OutlineWindows.Plan(boxes, p, Width, Height)).Select(Name).Order();
        Assert.Equal(whole, cut);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ALargeHoldStaysWithTheHoldsOnIt_AndStillCountsAsLarge(int seed)
    {
        var seeds = Wall(seed, 700);
        var boxes = Boxes(seeds);
        var whole = OutlineWindows.Bases(boxes, Enumerable.Range(0, seeds.Count).ToList());

        var found = OutlineParts.Plan(seeds, Width, Height).SelectMany(p => OutlineWindows.Bases(boxes, p)).ToDictionary();

        Assert.NotEmpty(whole);
        Assert.Equal(whole.Keys.Order(), found.Keys.Order());
        Assert.All(whole, b => Assert.Equal(b.Value, found[b.Key]));
    }

    [Fact]
    public void TheFirstPart_IsNotTheLargestGroup()
    {
        // 200 equal holds close together hang in few windows; the others stand apart.
        var close = Enumerable.Range(0, 200).Select(i => Box(1500 + (45 * (i % 20)), 1300 + (45 * (i / 20)), 30));
        var apart = Enumerable.Range(0, 120).Select(i => Box(150 + (300 * (i % 12)), i / 12 < 5 ? 80 + (220 * (i / 12)) : 1950 + (200 * ((i / 12) - 5)), 34));
        List<HoldSeed> seeds = [.. close, .. apart];

        var parts = OutlineParts.Plan(seeds, Width, Height);

        Assert.True(parts.Count > 2);
        Assert.True(parts[0].Length < parts.Max(p => p.Length));
    }

    [Fact]
    public void ACrowdedMiddle_WithAHoldThatIsOnlyJustLarge_DoesNotTakeTheRestOfThePhotoWithIt()
    {
        // Among these medium holds alone it does not count as large. The small ones that change that are the many at the edge
        // that share a window, not those around the middle with a window each.
        var middle = Enumerable.Range(0, 200).Select(i => Box(1500 + (55 * (i % 20)), 1250 + (45 * (i / 20)), 44));
        List<HoldSeed> large = [Box(2000, 1800, 66), Box(1985, 1800, 24), Box(2015, 1800, 24)];
        var single = Enumerable.Range(0, 120).Select(i => Box(150 + (330 * (i % 12)), i / 12 < 5 ? 80 + (220 * (i / 12)) : 1950 + (200 * ((i / 12) - 5)), 30));
        var edge = Enumerable.Range(0, 240).Select(i => Box(100 + (34 * (i % 60)), 2920 + (28 * (i / 60)), 26));
        List<HoldSeed> seeds = [.. middle, .. large, .. single, .. edge];
        var boxes = Boxes(seeds);

        var parts = OutlineParts.Plan(seeds, Width, Height);

        Assert.Equal([200], OutlineWindows.Bases(boxes, Enumerable.Range(0, seeds.Count).ToList()).Keys);
        Assert.Equal([200], parts.SelectMany(p => OutlineWindows.Bases(boxes, p).Keys));
        Assert.All(parts, p => Assert.InRange(OutlineWindows.Plan(boxes, p, Width, Height).Count, 1, 2 * OutlineParts.Windows));
    }

    [Fact]
    public void AFirstPartThatLacksSmallHolds_TakesAFewFromAround_NotAVolumeFullOfThem()
    {
        // A large hold with two small ones on it, medium ones far apart, a volume with 300 small ones, and some small ones alone.
        List<HoldSeed> large = [Box(2016, 1512, 130), Box(1990, 1512, 40), Box(2045, 1512, 40)];
        var medium = Enumerable.Range(0, 6).Select(i => Box(1300 + (260 * i), 1100, 75));
        List<HoldSeed> volume = [Box(3000, 2250, 1400), .. Enumerable.Range(0, 300).Select(i => Box(2350 + (65 * (i % 20)), 1800 + (60 * (i / 20)), 40))];
        var alone = Enumerable.Range(0, 40).Select(i => Box(100 + (390 * (i % 10)), 100 + (200 * (i / 10)), 40));
        List<HoldSeed> seeds = [.. large, .. medium, .. volume, .. alone];

        var parts = OutlineParts.Plan(seeds, Width, Height);

        Assert.Contains(0, OutlineWindows.Bases(Boxes(seeds), Enumerable.Range(0, seeds.Count).ToList()).Keys);
        Assert.Contains(parts, p => p.Length > 300);
        Assert.InRange(parts[0].Length, 1, 60);
    }

    [Fact]
    public void FewHolds_AndAPhotoOfUnknownSize_StayOnePart()
    {
        Assert.Single(OutlineParts.Plan(Wall(1, 0), Width, Height));
        Assert.Single(OutlineParts.Plan([.. Enumerable.Range(0, 300).Select(i => Box(i * 12, 500, 10))], 0, 0));
    }

    [Fact]
    public void HoldsWithoutABox_AreCutToo()
    {
        var seeds = Enumerable.Range(0, 100).Select(i => new HoldSeed(0.05 + (0.09 * (i % 10)), 0.05 + (0.09 * (i / 10)), 0.01)).ToList();

        var parts = OutlineParts.Plan(seeds, Width, Height);

        Assert.Equal([25, 25, 25, 25], parts.Select(p => p.Length));
    }

    // Small holds all over, and large ones that carry three each.
    private static List<HoldSeed> Wall(int seed, int count)
    {
        var random = new Random(seed);
        List<HoldSeed> seeds = [];
        for (var i = 0; i < count; i++)
        {
            seeds.Add(Box(random.Next(100, Width - 100), random.Next(100, Height - 100), random.Next(18, 60)));
        }

        for (var i = 0; i < 6; i++)
        {
            double x = 400 + (600 * i), y = 500 + (300 * i);
            seeds.Add(Box(x, y, 220));
            seeds.AddRange([Box(x - 50, y, 30), Box(x + 50, y, 30), Box(x, y + 60, 30)]);
        }

        return seeds;
    }

    private static HoldSeed Box(double x, double y, double side) =>
        HoldSeed.FromPixelBox(x - (side / 2), y - (side / 2), side, side * 0.8, Width, Height);

    private static List<OutlineBox> Boxes(List<HoldSeed> seeds) => [.. seeds.Select(s => OutlineBox.Of(s, Width, Height))];

    private static string Name(List<int> window) => string.Join(',', window.Order());
}
