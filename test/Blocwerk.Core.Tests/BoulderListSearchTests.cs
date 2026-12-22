// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Walls;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The boulder list's search matches what a row shows (name, grade, setters), ignoring case and accents, and needs every
/// word of the query to match somewhere.
/// </summary>
public class BoulderListSearchTests
{
    private static BoulderListItem Item(string name, string? grade = null, params string[] setters) =>
        new(new Boulder { Name = name, Grade = grade }, 0, false, false, false, null, 0, null, setters.Length > 0 ? setters : null);

    private static bool Finds(string query, BoulderListItem item) =>
        BoulderListSearch.Matches(item, BoulderListSearch.Terms(query));

    [Theory]
    [InlineData("crimp")]
    [InlineData("CRIMP")]
    [InlineData("Crimp Line")]
    [InlineData("line crimp")]
    public void MatchesTheNameIgnoringCaseAndWordOrder(string query)
    {
        Assert.True(Finds(query, Item("Crimp line")));
    }

    [Theory]
    [InlineData("eclair", "Éclair")]
    [InlineData("ÉCLAIR", "eclair")]
    [InlineData("muller", "Müller's traverse")]
    [InlineData("gross", "Großer Riss")]
    [InlineData("GROSSER", "GROẞER RISS")]
    [InlineData("lodz", "Łódź")]
    [InlineData("oresund", "Øresund")]
    [InlineData("aero", "Æro")]
    [InlineData("dakovo", "Đakovo")]
    [InlineData("oeuvre", "Œuvre")]
    public void IgnoresAccents(string query, string name)
    {
        Assert.True(Finds(query, Item(name)));
    }

    [Fact]
    public void MatchesTheGradeAndTheSetter()
    {
        var item = Item("Crimp line", "6A+", "Zoë");

        Assert.True(Finds("6a+", item));
        Assert.True(Finds("zoe", item));
        Assert.True(Finds("6a crimp zoe", item));
    }

    /// <summary>What the row shows as "5–6B" is found by each grade in it, and so is a family by a variant's grade.</summary>
    [Theory]
    [InlineData("6b", true)]
    [InlineData("5 loop", true)]
    [InlineData("7a", true)]
    [InlineData("7b", false)]
    public void FindsTheLapGrades_AndTheVariantsGrades(string query, bool found)
    {
        var item = Item("Loop", "5");
        var family = BoulderFamilies.Rows([
            new BoulderFamilyMember(item.Boulder.Id, null, "Loop", "5", false, false) { LapGrades = ["6A", "6B"] },
            new BoulderFamilyMember(Guid.NewGuid(), item.Boulder.Id, "Hard loop", "7A", false, false),
        ])[item.Boulder.Id];

        Assert.Equal(found, BoulderListSearch.Matches(item, BoulderListSearch.Terms(query), family));
    }

    [Fact]
    public void EveryWordHasToMatch()
    {
        Assert.False(Finds("crimp sloper", Item("Crimp line", "6A+")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AnEmptyQueryMatchesEverything(string? query)
    {
        Assert.Empty(BoulderListSearch.Terms(query));
        Assert.True(BoulderListSearch.Matches(Item("Anything"), BoulderListSearch.Terms(query)));
    }
}
