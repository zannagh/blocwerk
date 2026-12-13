// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Demo;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// Occasional climbers (ticks on fewer than <see cref="DemoClimbers.MinDays"/> separate days) get no profile of their
/// own: their ticks fold into the Ghost only together with at least one other, a lone one's stay behind, and their
/// ratings never come over. The scenario's Anna ticks on five days and comes over under a pseudonym.
/// </summary>
public sealed class DemoClimberFoldTests
{
    [Fact]
    public async Task ALoneOccasionalClimber_IsLeftOut_NotFoldedIntoTheGhost()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);
        await AddAsync(h, s.Published, s.Ben.Id, 0, 0);
        await RateAsync(h, s.Published, s.Ben.Id);

        var result = await DemoSourceScenario.CopyAsync(h);

        var (attempts, ratings) = await StatsAsync(h, result.WallId);
        Assert.Equal(5, attempts.Count);
        Assert.DoesNotContain(attempts, a => a.UserId == GhostUser.Id);
        Assert.Single(attempts.Select(a => a.UserId).Distinct());
        Assert.Equal(4, Assert.Single(ratings).Stars);
    }

    [Fact]
    public async Task TwoOccasionalClimbers_FoldIntoTheGhost_AndTheirRatingsStayBehind()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);
        var carl = await h.AddMemberAsync("carl__sub-carl", WallRole.Member);
        await AddAsync(h, s.Published, s.Ben.Id, 0, 1);
        await AddAsync(h, s.Published, carl.Id, 0);
        await RateAsync(h, s.Published, s.Ben.Id);

        var result = await DemoSourceScenario.CopyAsync(h);

        var (attempts, ratings) = await StatsAsync(h, result.WallId);
        Assert.Equal(8, attempts.Count);
        Assert.Equal(3, attempts.Count(a => a.UserId == GhostUser.Id));
        Assert.Equal(4, Assert.Single(ratings).Stars);
    }

    [Fact]
    public async Task TheThreshold_CountsDays_NotTicks()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);
        var carl = await h.AddMemberAsync("carl__sub-carl", WallRole.Member);
        await AddAsync(h, s.Published, s.Ben.Id, 0, 0, 0, 0, 0, 0, 0, 0);
        await AddAsync(h, s.Published, carl.Id, 0, 2, 4);

        var result = await DemoSourceScenario.CopyAsync(h);

        var (attempts, _) = await StatsAsync(h, result.WallId);
        Assert.Equal(8, attempts.Count);
        Assert.DoesNotContain(attempts, a => a.UserId == GhostUser.Id);
        Assert.Equal([3, 5], attempts.GroupBy(a => a.UserId).Select(g => g.Count()).Order());
    }

    [Fact]
    public void TicksAlreadyTheGhosts_StayTheGhosts_AndDoNotCountAsAFoldedClimber()
    {
        var lone = Guid.NewGuid();
        var climbers = new DemoClimbers([(GhostUser.Id, DateTimeOffset.UtcNow), (lone, DateTimeOffset.UtcNow)]);
        var people = new DemoPseudonyms([], _ => false);

        Assert.Equal(GhostUser.Id, climbers.TickBy(GhostUser.Id, people));
        Assert.Null(climbers.TickBy(lone, people));
        Assert.Null(climbers.RatingBy(lone, people));
        Assert.Empty(people.Created);
    }

    private static async Task AddAsync(WallTestHarness h, Guid boulderId, Guid userId, params int[] daysAgo)
    {
        await using var db = h.CreateContext();
        db.Attempts.AddRange(daysAgo.Select(d => new Attempt
        {
            BoulderId = boulderId,
            UserId = userId,
            Type = AttemptType.Attempt,
            Timestamp = DemoSourceScenario.DaysAgo(d),
        }));
        await db.SaveChangesAsync();
    }

    private static async Task RateAsync(WallTestHarness h, Guid boulderId, Guid userId)
    {
        await using var db = h.CreateContext();
        db.BoulderRatings.Add(new BoulderRating { BoulderId = boulderId, UserId = userId, Stars = 2 });
        await db.SaveChangesAsync();
    }

    private static async Task<(List<Attempt> Attempts, List<BoulderRating> Ratings)> StatsAsync(WallTestHarness h, Guid demoId)
    {
        await using var db = h.CreateContext();
        db.HiddenAccountIds = [];
        var main = await db.Boulders.SingleAsync(b => b.WallId == demoId && b.Name == "Crimp line");
        return (await db.Attempts.Where(a => a.BoulderId == main.Id).ToListAsync(),
            await db.BoulderRatings.Where(r => r.BoulderId == main.Id).ToListAsync());
    }
}
