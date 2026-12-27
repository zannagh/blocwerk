// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The order of a person's list of gyms.</summary>
public sealed class GymOrderTests
{
    [Fact]
    public void Sort_PutsHomeFirst_ThenStarredByName_ThenTheRestByName_IgnoringCase()
    {
        var (home, starredB, starredA, plainB, plainA) = (Gym("Zeta"), Gym("beta"), Gym("Alpha"), Gym("delta"), Gym("Charlie"));
        var favourites = new HashSet<Guid> { starredB.Id, starredA.Id, home.Id };

        var sorted = GymOrder.Sort([plainB, starredB, plainA, home, starredA], favourites, home.Id);

        Assert.Equal([home, starredA, starredB, plainA, plainB], sorted);
    }

    [Fact]
    public void Sort_WithoutAHome_OrdersByStarsAndName_AndAHomeThatIsNotListedChangesNothing()
    {
        var (starred, plain) = (Gym("Zeta"), Gym("Alpha"));

        Assert.Equal([starred, plain], GymOrder.Sort([plain, starred], new HashSet<Guid> { starred.Id }, null));
        Assert.Equal([plain, starred], GymOrder.Sort([starred, plain], new HashSet<Guid>(), Guid.NewGuid()));
    }

    [Fact]
    public void Sort_KeepsGymsOfTheSameNameInTheOrderTheyCame()
    {
        var (first, second, third) = (Gym("Same"), Gym("same"), Gym("SAME"));

        Assert.Equal([second, third, first], GymOrder.Sort([second, third, first], new HashSet<Guid>(), null));
    }

    [Fact]
    public void Sort_ComparesByOrdinalLetters_NotByTheCulture()
    {
        var (accented, plain) = (Gym("Éclair"), Gym("Zebra"));

        Assert.Equal([plain, accented], GymOrder.Sort([accented, plain], new HashSet<Guid>(), null));
    }

    private static GymView Gym(string name) => new(Guid.NewGuid(), name, GymKind.Gym, "Street 1", null, null, null, false, false, null);
}
