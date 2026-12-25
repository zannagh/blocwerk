// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>How a gym's map words the age of a set, at every threshold.</summary>
public sealed class GymMapWordsTests
{
    private static readonly DateOnly Today = new(2026, 6, 15);

    [Theory]
    [InlineData(0, "fresh", "Set today", "set today")]
    [InlineData(1, "fresh", "Set yesterday", "1 day old")]
    [InlineData(7, "fresh", "Set 7 days ago", "7 days old")]
    [InlineData(8, "month", "Set 8 days ago", "8 days old")]
    [InlineData(13, "month", "Set 13 days ago", "13 days old")]
    [InlineData(14, "month", "Set 2 weeks ago", "2 weeks old")]
    [InlineData(28, "month", "Set 4 weeks ago", "4 weeks old")]
    [InlineData(29, "older", "Set 4 weeks ago", "4 weeks old")]
    [InlineData(59, "older", "Set 8 weeks ago", "8 weeks old")]
    [InlineData(60, "older", "Set 2 months ago", "2 months old")]
    public void EachThreshold_HasItsColourAndWords(int days, string age, string onCard, string onMap)
    {
        var card = Card(3, Today.AddDays(-days));

        Assert.Equal(age, GymMapWords.Age(GymMapWords.Days(card.LastSet, Today)));
        Assert.Equal($"3 boulders · {onCard}", GymMapWords.Meta(card, Today));
        Assert.Equal([["3 boulders", onMap], ["3 boulders"], ["3"]], GymMapWords.Lines(card, Today));
    }

    [Fact]
    public void ADayToCome_CountsAsToday()
    {
        var card = Card(1, Today.AddDays(3));

        Assert.Equal(0, GymMapWords.Days(card.LastSet, Today));
        Assert.Equal("1 boulder · Set today", GymMapWords.Meta(card, Today));
    }

    [Fact]
    public void WithoutADate_NothingIsSaidAboutTheAge()
    {
        var card = Card(2, null);

        Assert.Null(GymMapWords.Days(null, Today));
        Assert.Equal("none", GymMapWords.Age(null));
        Assert.Equal("2 boulders", GymMapWords.Meta(card, Today));
        Assert.Equal([["2 boulders"], ["2"]], GymMapWords.Lines(card, Today));
    }

    [Fact]
    public void WithoutBoulders_TheMapSaysSo()
    {
        Assert.Equal([["No boulders yet"]], GymMapWords.Lines(Card(0, null), Today));
        Assert.Equal("No boulders", GymMapWords.Meta(Card(0, null), Today));
    }

    private static GymSectionCard Card(int boulders, DateOnly? set) => new(Guid.NewGuid(), "Cave", boulders, set, []);
}
