// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Whose made-up name changes inside one visit when somebody else comes or goes (<see cref="VisitorIdentities"/>). Walls,
/// secret and people are fixed, so every run sees the same names.
/// </summary>
public sealed class VisitorNameCollisionTests
{
    [Fact]
    public void WithoutACollision_JoiningLeavingOrChangingConsent_MovesNobodyElsesName()
    {
        // People whose own first name nobody else has.
        var visit = Visit(1);
        var people = Numbered(0, 400).GroupBy(p => SoloName(visit, p)).Where(g => g.Count() == 1).Select(g => g.Single()).Take(40).ToList();
        var newcomer = Numbered(1000, 400).First(p => people.All(q => SoloName(visit, q) != SoloName(visit, p)));
        var before = VisitorIdentities.Assign(visit, people);

        var joined = VisitorIdentities.Assign(visit, people.Append(newcomer));
        var left = VisitorIdentities.Assign(visit, people.Skip(1));
        var consented = VisitorIdentities.Assign(visit, people.Skip(1).Append(people[0] with { Shares = true }));

        Assert.Equal(40, people.Count);
        Assert.All(people, p => Assert.Equal(SoloName(visit, p), before[p.Id].Name));
        Assert.All(people, p => Assert.Equal(before[p.Id].Name, joined[p.Id].Name));
        Assert.All(people.Skip(1), p => Assert.Equal(before[p.Id].Name, left[p.Id].Name));
        Assert.All(people.Skip(1), p => Assert.Equal(before[p.Id].Name, consented[p.Id].Name));
        Assert.Equal(people[0].Name, consented[people[0].Id].Name);
    }

    [Fact]
    public void InACollision_OnlyTheCollisionPartnerMoves_WhenNobodyElseWantsEitherOfTheirNames()
    {
        for (var wall = 1; wall <= 100; wall++)
        {
            var visit = Visit(wall);
            var pair = Numbered(0, 400).GroupBy(p => SoloName(visit, p)).First(g => g.Count() == 2).ToList();
            var names = VisitorIdentities.Assign(visit, pair).Values.Select(i => i.Name).ToHashSet();

            // Nobody else's first name is one of the pair's two, the one the mover falls back to included, or another's.
            var others = Numbered(5000, 60).DistinctBy(p => SoloName(visit, p)).Where(p => !names.Contains(SoloName(visit, p))).Take(20).ToList();
            var together = VisitorIdentities.Assign(visit, others.Concat(pair));
            var keeper = pair.Single(p => together[p.Id].Name == SoloName(visit, p));
            var mover = pair.Single(p => p != keeper);

            var withoutTheKeeper = VisitorIdentities.Assign(visit, others.Append(mover));

            Assert.Equal(20, others.Count);
            Assert.NotEqual(together[keeper.Id].Name, together[mover.Id].Name);
            Assert.Equal(SoloName(visit, mover), withoutTheKeeper[mover.Id].Name);
            Assert.All(others, p => Assert.Equal(together[p.Id].Name, withoutTheKeeper[p.Id].Name));
        }
    }

    [Fact]
    public void WhenSomebodyLeaves_NamesMoveOnlyAlongOneChain_EachPersonTakesTheNameJustLeft()
    {
        // 60 possible names for 30 people, so that chains are common; with the real pool a second person moves very rarely.
        var names = PseudonymPool.Names.Take(12).ToList();
        string[] prefixes = ["Aa", "Bb", "Cc", "Dd", "Ee"];
        var longest = 0;
        for (var wall = 1; wall <= 200; wall++)
        {
            var visit = Visit(wall);
            var people = Numbered(0, 30).ToList();
            var before = VisitorIdentities.Assign(visit, people, names, prefixes);

            var after = VisitorIdentities.Assign(visit, people.Skip(1), names, prefixes);

            var moved = people.Skip(1).Where(p => before[p.Id].Name != after[p.Id].Name).ToList();
            longest = Math.Max(longest, moved.Count);
            for (var left = before[people[0].Id].Name; moved.Count > 0;)
            {
                var next = Assert.Single(moved, p => after[p.Id].Name == left);
                left = before[next.Id].Name;
                moved.Remove(next);
            }
        }

        Assert.True(longest >= 3, $"the longest chain had {longest} people: the walls no longer show what this is about");
    }

    /// <summary>People with fixed ids who do not share their info.</summary>
    /// <param name="from">The first one's number.</param>
    /// <param name="count">How many.</param>
    /// <returns>The people.</returns>
    internal static IEnumerable<VisitorPerson> Numbered(int from, int count) =>
        Enumerable.Range(from, count).Select(i => new VisitorPerson(new Guid(i + 1, 0, 0, new byte[8]), $"P{i}", false, false));

    private static VisitKey Visit(int wall) =>
        VisitKey.Restore(new Guid(wall, 1, 0, new byte[8]), Enumerable.Range(1, VisitKey.SecretBytes).Select(i => (byte)i).ToArray());

    private static string SoloName(VisitKey visit, VisitorPerson person) => VisitorIdentities.Assign(visit, [person])[person.Id].Name;
}
