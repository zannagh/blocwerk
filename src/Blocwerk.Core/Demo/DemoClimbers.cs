// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Demo;

/// <summary>
/// Who of the source wall's climbers comes over under a pseudonym, who folds into the Ghost, and whose ticks stay behind.
/// A climber who ticked the copied boulders on at least <see cref="MinDays"/> separate days is a regular and gets a
/// pseudonym. The others are occasional: a handful of days can point at one person (the friend who came twice), so they
/// get no profile of their own. Their ticks fold into the Ghost only when at least <see cref="MinFolded"/> of them fold
/// together, as one folded climber would make the Ghost that one person; otherwise their ticks stay behind. Ticks already
/// credited to the Ghost on the source (erased accounts) stay the Ghost's.
/// </summary>
internal sealed class DemoClimbers
{
    /// <summary>The fewest separate days with ticks on the copied boulders a climber needs to come over under a pseudonym.</summary>
    public const int MinDays = 3;

    /// <summary>The fewest occasional climbers that fold into the Ghost together; fewer, and their ticks stay behind.</summary>
    public const int MinFolded = 2;

    private readonly HashSet<Guid> regulars;
    private readonly bool fold;

    /// <summary>Initializes a new instance of the <see cref="DemoClimbers"/> class from the ticks being copied.</summary>
    /// <param name="ticks">Who ticked, and when, on the copied boulders.</param>
    public DemoClimbers(IEnumerable<(Guid UserId, DateTimeOffset Timestamp)> ticks)
    {
        var days = ticks.Where(t => !GhostUser.Is(t.UserId))
            .GroupBy(t => t.UserId)
            .ToDictionary(g => g.Key, g => g.Select(t => t.Timestamp.UtcDateTime.Date).Distinct().Count());
        regulars = [.. days.Where(d => d.Value >= MinDays).Select(d => d.Key)];
        fold = days.Count - regulars.Count >= MinFolded;
    }

    /// <summary>The user a tick of <paramref name="userId"/> is credited to on the demo, or null when it stays behind.</summary>
    /// <param name="userId">The climber on the source wall.</param>
    /// <param name="people">The copy's pseudonyms.</param>
    /// <returns>A pseudonym, the Ghost, or null.</returns>
    public Guid? TickBy(Guid userId, DemoPseudonyms people)
    {
        if (GhostUser.Is(userId))
        {
            return GhostUser.Id;
        }

        if (regulars.Contains(userId))
        {
            return people.For(userId);
        }

        return fold ? GhostUser.Id : null;
    }

    /// <summary>
    /// The user a rating of <paramref name="userId"/> is credited to, or null when it stays behind: only regulars' ratings
    /// come over, as a rating is one per person and boulder and the Ghost would rate many times.
    /// </summary>
    /// <param name="userId">The rater on the source wall.</param>
    /// <param name="people">The copy's pseudonyms.</param>
    /// <returns>A pseudonym, or null.</returns>
    public Guid? RatingBy(Guid userId, DemoPseudonyms people) =>
        regulars.Contains(userId) && people.For(userId) is var id && id != GhostUser.Id ? id : null;
}
