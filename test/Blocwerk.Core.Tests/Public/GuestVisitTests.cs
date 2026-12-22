// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;

namespace Blocwerk.Core.Tests.Public;

/// <summary>The names of one visit (<see cref="GuestVisit"/>).</summary>
public sealed class GuestVisitTests
{
    [Fact]
    public void OneVisitKeepsItsNames_AndTheNextVisitHasOthers()
    {
        var people = Enumerable.Range(0, 12).Select(i => Person($"Member{i} Real{i}", GuestShowing.MadeUp)).ToList();
        var visit = new GuestVisit();

        var first = Names(visit.Meet(people), people);
        var again = Names(visit.Meet(people), people);
        var fewer = Names(visit.Meet(people.Skip(3).ToList()), people.Skip(3).ToList());
        var other = Names(new GuestVisit().Meet(people), people);

        Assert.Equal(first, again);
        Assert.Equal(first.Skip(3), fewer);
        Assert.Equal(first.Count, first.Distinct().Count());
        Assert.True(first.Zip(other).Count(p => p.First == p.Second) < 3);
    }

    /// <summary>A made-up name taking the place of the real one would tell the visitor whose it is.</summary>
    [Fact]
    public void WhoeverWasSeenByName_IsLeftOutOnceTheyStopSharing_ForThisVisitOnly()
    {
        var anna = Person("Anna Berg", GuestShowing.AsThemselves);
        var stopped = anna with { Showing = GuestShowing.MadeUp };
        var visit = new GuestVisit();

        Assert.Equal(new GuestIdentity("Anna Berg", false), visit.Meet([anna]).Of(anna.Id));
        var after = visit.Meet([stopped]);

        Assert.Null(after.Of(anna.Id));
        Assert.Equal("a setter", after.Byline([anna.Id]));
        Assert.True(new GuestVisit().Meet([stopped]).Of(anna.Id)!.MadeUp);
    }

    [Fact]
    public void AMadeUpName_SharesNoPartWithARealOne_NotEvenOfSomebodyWhoIsNotShown()
    {
        // Every first name but two belongs to somebody, some of them hidden.
        var people = GuestNamePool.First.Skip(2).Select((n, i) => Person($"{n.ToUpperInvariant()} Huber", i % 2 == 0 ? GuestShowing.LeftOut : GuestShowing.MadeUp)).ToList();

        var names = Names(new GuestVisit().Meet(people), people);

        Assert.NotEmpty(names);
        Assert.All(names, n => Assert.Contains(n.Split(' ')[0], GuestNamePool.First.Take(2)));
        Assert.Equal(names.Count, names.Distinct().Count());
    }

    [Fact]
    public void ABylineNamesEverybodyShown_AndSaysASetterForTheRest()
    {
        var clara = Person("Clara Stein", GuestShowing.AsThemselves);
        var gone = Person("Tobias Falk", GuestShowing.LeftOut);

        Assert.Equal(Services.BoulderSetterNames.Format(["Clara Stein", "a setter"]), new GuestVisit().Meet([clara, gone]).Byline([clara.Id, gone.Id, Guid.NewGuid()]));
    }

    private static GuestPerson Person(string name, GuestShowing showing) => new(Guid.NewGuid(), name, [], showing);

    private static List<string> Names(GuestCast cast, IEnumerable<GuestPerson> people) => people.Select(p => cast.Of(p.Id)).OfType<GuestIdentity>().Select(i => i.Name).ToList();
}
