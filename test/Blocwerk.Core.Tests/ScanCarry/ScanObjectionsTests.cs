// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.ScanCarry;

namespace Blocwerk.Core.Tests.ScanCarry;

/// <summary>The photo matcher's pairs stand unless something speaks against them; nothing is ever linked by 3D.</summary>
public class ScanObjectionsTests
{
    private static readonly Guid Panel = new(9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    private readonly List<ScanPair> pairs = [];
    private readonly Dictionary<Guid, ScanSpot> old = [];
    private readonly Dictionary<Guid, ScanSpot> now = [];
    private readonly List<(Guid A, Guid B)> links = [];

    public ScanObjectionsTests()
    {
        for (var i = 0; i < 20; i++)
        {
            var (a, b) = ((i % 5) * 400.0, (i / 5) * 400.0);
            old[Old(i)] = new ScanSpot(null, "0", a, b, 30);
            now[New(i)] = new ScanSpot(Panel, "0", a + 8, b, 30);
            pairs.Add(new ScanPair(Old(i), New(i), 0.9, true, 5));
        }
    }

    [Fact]
    public void PairsNothingSpeaksAgainst_Stand() => Assert.Empty(Find());

    [Fact]
    public void AHoldThePhotoMatcherDidNotFind_IsNeverLinkedOrAsked_HoweverWell3DFits()
    {
        pairs.RemoveAt(6);

        Assert.Empty(Find());
    }

    [Theory]
    [InlineData(0.44, true, 5, ScanReason.PhotoUnsure)]
    [InlineData(0.9, false, 5, ScanReason.PhotoUnsure)]
    [InlineData(0.9, true, 31, ScanReason.Colour)]
    public void AnUnsurePick_OrAnotherColour_IsAsked(double confidence, bool sure, double colour, ScanReason reason)
    {
        pairs[6] = new ScanPair(Old(6), New(6), confidence, sure, colour);

        Assert.Equal(new ScanProposal(Old(6), New(6), reason, confidence), Assert.Single(Find()));
    }

    [Fact]
    public void AClearPair_IsNotAskedForConfidenceOrOldSize_ButStillForColour()
    {
        old[Old(5)] = old[Old(5)] with { HalfMm = 300 };
        pairs[5] = pairs[5] with { Clear = true };
        pairs[6] = new ScanPair(Old(6), New(6), 0.3, false, 5, Clear: true);
        pairs[7] = new ScanPair(Old(7), New(7), 0.9, true, 31, Clear: true);

        Assert.Equal((Old(7), ScanReason.Colour), Find().Select(p => (p.OldId, p.Reason)).Single());
    }

    [Fact]
    public void AClearPair_IsStillAsked_WhenAnotherNewHoldIsAtItsOldSpot()
    {
        pairs[6] = pairs[6] with { NewId = New(7), Clear = true };
        pairs[7] = pairs[7] with { NewId = New(6), Clear = true };

        Assert.Equal(2, Find().Count(p => p.Reason == ScanReason.SpotDiffers));
    }

    [Fact]
    public void SwappedLookalikes_AreBothAsked()
    {
        pairs[6] = pairs[6] with { NewId = New(7) };
        pairs[7] = pairs[7] with { NewId = New(6) };

        Assert.Equal([(Old(6), ScanReason.SpotDiffers), (Old(7), ScanReason.SpotDiffers)], Find().Select(p => (p.OldId, p.Reason)));
    }

    [Fact]
    public void AMovedHold_WithNothingAtItsOldSpot_Stands()
    {
        now[New(6)] = now[New(6)] with { A = now[New(6)].A + 150 };

        Assert.Empty(Find());
    }

    [Theory]
    [InlineData(89, false)]
    [InlineData(91, true)]
    public void OnlyAnExtremeSizeDifference_IsAsked(double half, bool asked)
    {
        now[New(6)] = now[New(6)] with { HalfMm = half };

        Assert.Equal(asked, Find().Any(p => p.Reason == ScanReason.Size));
    }

    [Theory]
    [InlineData(6, 8, true)]
    [InlineData(6, 6, false)]
    public void TwoPhotosFarApart_AskAboutBothCopies(int one, int at, bool asked)
    {
        old[Old(50)] = old[Old(one)];
        now[New(50)] = now[New(at)] with { PanelId = null };
        pairs.Add(new ScanPair(Old(50), New(50), 0.9, true, 5));
        links.Add((Old(one), Old(50)));

        Assert.Equal(asked ? 2 : 0, Find().Count(p => p.Reason == ScanReason.PhotosDisagree));
    }

    [Fact]
    public void WithoutWallPositions_OnlyThePhotoObjectionsApply()
    {
        pairs[6] = pairs[6] with { NewId = New(7), Colour = null };
        pairs[8] = pairs[8] with { Colour = 40 };
        old.Clear();
        now.Clear();

        Assert.Equal(Old(8), Assert.Single(Find()).OldId);
    }

    private static Guid Old(int i) => new(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)i);

    private static Guid New(int i) => new(2, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)i);

    private IReadOnlyList<ScanProposal> Find() => ScanObjections.Find(pairs, old, now, links);
}
