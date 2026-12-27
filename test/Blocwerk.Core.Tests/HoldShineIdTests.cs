// <copyright file="HoldShineIdTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Contracts.Documents;
using Blocwerk.Shared.Ui.Overlay;

namespace Blocwerk.Core.Tests;

/// <summary>The shine's outline id: the same on every render of one geometry, different for another.</summary>
public class HoldShineIdTests
{
    private static readonly DocumentPoint[] Outline = [new(0.01, 0), new(0, 0.01), new(-0.01, 0), new(0, -0.01)];

    [Fact]
    public void TheSameGeometry_GetsTheSameId()
    {
        var first = HoldShineId.For(0.4, 0.5, 0.02, false, 1, Outline, null);
        var again = HoldShineId.For(0.4, 0.5, 0.02, false, 1, [.. Outline], null);

        Assert.Equal(first, again);
        Assert.Matches("^hold-shine-[0-9a-f]{16}$", first);
    }

    [Fact]
    public void AnyDifferenceInTheGeometry_GivesAnotherId()
    {
        var plain = HoldShineId.For(0.4, 0.5, 0.02, false, 1, Outline, null);
        DocumentPoint[] moved = [new(0.01, 0), new(0, 0.011), new(-0.01, 0), new(0, -0.01)];

        Assert.NotEqual(plain, HoldShineId.For(0.41, 0.5, 0.02, false, 1, Outline, null));
        Assert.NotEqual(plain, HoldShineId.For(0.4, 0.5, 0.02, true, 1, Outline, null));
        Assert.NotEqual(plain, HoldShineId.For(0.4, 0.5, 0.02, false, 1, moved, null));
        Assert.NotEqual(plain, HoldShineId.For(0.4, 0.5, 0.02, false, 1, null, null));
        Assert.NotEqual(plain, HoldShineId.For(0.4, 0.5, 0.02, false, 1, Outline, [Outline]));
    }
}
