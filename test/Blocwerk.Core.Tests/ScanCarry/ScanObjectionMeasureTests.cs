// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.ScanCarry;

namespace Blocwerk.Core.Tests.ScanCarry;

/// <summary>The numbers behind each scan objection, for the diagnostics: the rule that fired and what it weighed.</summary>
public class ScanObjectionMeasureTests
{
    private static readonly Guid Panel = new(9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    private readonly List<ScanPair> pairs = [];
    private readonly Dictionary<Guid, ScanSpot> old = [];
    private readonly Dictionary<Guid, ScanSpot> now = [];
    private readonly List<(Guid A, Guid B)> links = [];

    public ScanObjectionMeasureTests()
    {
        // 20 holds 400 mm apart, every pick 8 mm to the right of its old spot: the shift the spot rule expects.
        for (var i = 0; i < 20; i++)
        {
            var (a, b) = ((i % 5) * 400.0, (i / 5) * 400.0);
            old[Old(i)] = new ScanSpot(null, "0", a, b, 30);
            now[New(i)] = new ScanSpot(Panel, "0", a + 8, b, 30);
            pairs.Add(new ScanPair(Old(i), New(i), 0.9, true, 5));
        }
    }

    [Fact]
    public void AColourObjection_CarriesTheColourDistance()
    {
        pairs[6] = pairs[6] with { Colour = 45 };

        var facts = Measure()[Old(6)];

        Assert.Equal((ScanReason.Colour, 0.9, true, 45.0, 1.0), (facts.Rule, facts.Confidence, facts.Sure, facts.Colour, facts.SizeRatio));
        Assert.Equal(0, facts.SpotOffsetMm!.Value, 6);
    }

    [Fact]
    public void AnUnsurePick_CarriesTheMatchersConfidence()
    {
        pairs[6] = pairs[6] with { Confidence = 0.44 };

        var facts = Measure()[Old(6)];

        Assert.Equal((ScanReason.PhotoUnsure, 0.44, true), (facts.Rule, facts.Confidence, facts.Sure));
    }

    [Fact]
    public void ASizeObjection_CarriesTheRatio()
    {
        now[New(6)] = now[New(6)] with { HalfMm = 100 };

        var facts = Measure()[Old(6)];

        Assert.Equal(ScanReason.Size, facts.Rule);
        Assert.Equal(100 / 30.0, facts.SizeRatio!.Value, 6);
    }

    [Fact]
    public void SwappedLookalikes_CarryHowFarThePickIsFromTheExpectedSpot()
    {
        pairs[6] = pairs[6] with { NewId = New(7) };
        pairs[7] = pairs[7] with { NewId = New(6) };

        var facts = Measure();

        Assert.Equal((ScanReason.SpotDiffers, ScanReason.SpotDiffers), (facts[Old(6)].Rule, facts[Old(7)].Rule));
        Assert.Equal(400, facts[Old(6)].SpotOffsetMm!.Value, 6);
    }

    [Fact]
    public void TwoPhotosOfOneHold_CarryHowFarTheirPicksAreApart()
    {
        old[Old(50)] = old[Old(0)];
        now[New(50)] = now[New(1)] with { PanelId = null };
        pairs.Add(new ScanPair(Old(50), New(50), 0.9, true, 5));
        links.Add((Old(0), Old(50)));

        var facts = Measure();

        Assert.Equal((ScanReason.PhotosDisagree, ScanReason.PhotosDisagree), (facts[Old(0)].Rule, facts[Old(50)].Rule));
        Assert.Equal(400, facts[Old(0)].TwinsApartMm!.Value, 6);
    }

    /// <summary>Measures exactly what <see cref="ScanObjections.Find"/> asked, and nothing else.</summary>
    private Dictionary<Guid, ScanObjectionFacts> Measure()
    {
        var asked = ScanObjections.Find(pairs, old, now, links);
        var facts = ScanObjectionMeasure.Of(asked, pairs, old, now, links);
        Assert.Equal(asked.Select(a => (a.OldId, a.Reason)).Order(), facts.Select(f => (f.Key, f.Value.Rule)).Order());
        return facts;
    }

    private static Guid Old(int i) => new(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)i);

    private static Guid New(int i) => new(2, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)i);
}
