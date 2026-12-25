// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Holds;

namespace Blocwerk.Core.Tests.HoldColors;

/// <summary>The names people read are in one spelling; the stored keys keep theirs, because saved holds have them.</summary>
public sealed class HoldPaletteNamesTests
{
    [Fact]
    public void NamesAreBritish_AndTheStoredKeysStay()
    {
        Assert.Equal("Grey", HoldPalette.DisplayName("gray"));
        Assert.Equal("No colour", HoldPalette.DisplayName(null));
        Assert.Contains(HoldPalette.PlasticColors, c => c.Key == "gray");
        Assert.Equal("none", HoldPalette.Unknown.Key);
        Assert.All(HoldPalette.All.Append(HoldPalette.Unknown), c => Assert.DoesNotMatch("(?i)color|gray", c.DisplayName));
    }
}
