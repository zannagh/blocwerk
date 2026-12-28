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
    [InlineData(0, "fresh", "Set today")]
    [InlineData(1, "fresh", "Set yesterday")]
    [InlineData(7, "fresh", "Set 7 days ago")]
    [InlineData(8, "month", "Set 8 days ago")]
    [InlineData(13, "month", "Set 13 days ago")]
    [InlineData(14, "month", "Set 2 weeks ago")]
    [InlineData(28, "month", "Set 4 weeks ago")]
    [InlineData(29, "older", "Set 4 weeks ago")]
    [InlineData(59, "older", "Set 8 weeks ago")]
    [InlineData(60, "older", "Set 2 months ago")]
    public void EachThreshold_HasItsColourAndWords(int days, string age, string onCard)
    {
        var card = Card(3, Today.AddDays(-days));

        Assert.Equal(age, GymMapWords.Age(GymMapWords.Days(card.LastSet, Today)));
        Assert.Equal($"3 boulders · {onCard}", GymMapWords.Meta(card, Today));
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
    }

    [Fact]
    public void WithoutBoulders_TheMapSaysSo()
    {
        Assert.Equal("No boulders", GymMapWords.Meta(Card(0, null), Today));
        Assert.Null(GymMapWords.Done([]));
    }

    [Fact]
    public void TheNumberUnderAName_IsWhatTheReaderSentOrFlashedOfWhatShows()
    {
        // Nothing, a try, a send, a flash.
        Assert.Equal("2/4", GymMapWords.Done([0, 0, 1, 2]));
        Assert.Equal("0/1", GymMapWords.Done([0]));
    }

    [Fact]
    public void FloorNames_AreShortenedOnTheMapButNumberedWhenTheyWouldClash()
    {
        Assert.Equal(["G", "U"], GymMapWords.FloorLabels(["Ground floor", "Upper Floor"]));
        Assert.Equal(["L1", "L2"], GymMapWords.FloorLabels(["Level 1", "Level 2"]));
        Assert.Equal(["1", "2"], GymMapWords.FloorLabels(["Upper hall", "Upper house"]));
    }

    private static GymSectionCard Card(int boulders, DateOnly? set) => new(Guid.NewGuid(), "Cave", boulders, set, []);
}
