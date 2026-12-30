// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Helpers;

/// <summary>
/// What a climb counts while climbers disagree with the setter about its grade: the average of all votes, the set grade
/// being one of them.
/// </summary>
public static class DisputedGrade
{
    /// <summary>
    /// How many whole grades away from the set grade a vote may count at most. A vote further away counts as if it were
    /// this far, so all votes together never move the points further either.
    /// </summary>
    public const int FurthestVote = 2;

    /// <summary>From how many votes on a climb without a hardest grade the middle one holds the others.</summary>
    public const int MiddleFrom = 3;

    // Every whole grade's score, lowest first.
    private static readonly int[] Ladder = [.. GradeScoring.AllScores.Values.Order()];

    /// <summary>The points of a climb whose grade is disputed.</summary>
    /// <param name="setGrade">The setter's grade, in either scale.</param>
    /// <param name="votes">The other votes, one per person; one that is no known grade does not count.</param>
    /// <param name="isFlash">Whether it was flashed: the bonus comes on top of the average.</param>
    /// <returns>The points, or 0 without a set grade.</returns>
    public static int GetScore(string? setGrade, IEnumerable<string> votes, bool isFlash) =>
        GetScore(setGrade, votes.Select(v => new FeltGrade(v)), isFlash);

    /// <summary>As <see cref="GetScore(string?, IEnumerable{string}, bool)"/>, where a vote in a gym's level may reach further.</summary>
    /// <param name="setGrade">The setter's grade, in either scale.</param>
    /// <param name="votes">The other votes, one per person.</param>
    /// <param name="isFlash">Whether it was flashed.</param>
    /// <returns>The points, or 0 without a set grade.</returns>
    public static int GetScore(string? setGrade, IEnumerable<FeltGrade> votes, bool isFlash)
    {
        var set = GradeScoring.GetScore(setGrade, isFlash: false);
        if (set == 0)
        {
            return 0;
        }

        var middle = Position(set);
        var (lowest, highest) = (ScoreAt(middle - FurthestVote), ScoreAt(middle + FurthestVote));
        var counted = votes
            .Select(v => (Score: GradeScoring.GetScore(v.Grade, isFlash: false), Reach: GradeScoring.GetScore(v.Reach, isFlash: false)))
            .Where(v => v.Score > 0)
            .Select(v => v.Reach == 0
                ? Math.Clamp(v.Score, lowest, highest)
                : Math.Clamp(v.Score, Math.Min(lowest, v.Reach), Math.Max(highest, v.Reach)));
        var average = counted.Append(set).Average();
        return (int)Math.Round(average, MidpointRounding.AwayFromZero) + (isFlash ? GradeScoring.FlashBonus : 0);
    }

    /// <summary>
    /// The points of a climb of which the gym says only "at least this": the average of the climbers' votes alone. None counts
    /// below that grade, and from <see cref="MiddleFrom"/> votes on none further than <see cref="FurthestVote"/> grades from the
    /// middle one (of two middles the easier).
    /// </summary>
    /// <param name="from">The grade it is at least, in either scale.</param>
    /// <param name="votes">The votes, one per person.</param>
    /// <param name="isFlash">Whether it was flashed.</param>
    /// <returns>The points: those of <paramref name="from"/> without a vote, and 0 without that.</returns>
    public static int GetOpenTopScore(string? from, IEnumerable<string> votes, bool isFlash)
    {
        var least = GradeScoring.GetScore(from, isFlash: false);
        if (least == 0)
        {
            return 0;
        }

        var felt = votes.Select(v => GradeScoring.GetScore(v, isFlash: false)).Where(s => s > 0)
            .Select(s => Math.Max(s, least)).Order().ToList();
        if (felt.Count >= MiddleFrom)
        {
            var middle = Position(felt[(felt.Count - 1) / 2]);
            var (lowest, highest) = (ScoreAt(middle - FurthestVote), ScoreAt(middle + FurthestVote));
            felt = felt.Select(s => Math.Clamp(s, lowest, highest)).ToList();
        }

        var average = felt.Count == 0 ? least : felt.Average();
        return (int)Math.Round(average, MidpointRounding.AwayFromZero) + (isFlash ? GradeScoring.FlashBonus : 0);
    }

    // Where a score stands on the ladder; halfway between two rungs for one that lies between two grades.
    private static double Position(int score)
    {
        var above = Array.FindIndex(Ladder, s => s >= score);
        return above switch
        {
            < 0 => Ladder.Length - 1,
            0 => 0,
            _ => above - ((double)(Ladder[above] - score) / (Ladder[above] - Ladder[above - 1])),
        };
    }

    // The score at a position, stopping at the ladder's ends.
    private static int ScoreAt(double position)
    {
        var inside = Math.Clamp(position, 0, Ladder.Length - 1);
        var below = (int)Math.Floor(inside);
        var above = Math.Min(below + 1, Ladder.Length - 1);
        return (int)Math.Round(Ladder[below] + ((inside - below) * (Ladder[above] - Ladder[below])));
    }
}
