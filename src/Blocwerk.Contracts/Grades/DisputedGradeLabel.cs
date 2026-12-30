// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Helpers;

/// <summary>The grade a disputed climb counts as, as a grade: what <see cref="DisputedGrade"/> gives in points.</summary>
public static class DisputedGradeLabel
{
    /// <summary>
    /// The grade nearest to the average of the votes, the set grade being one of them, without a flash bonus. On an exact tie
    /// between two grades the one nearer to the set grade wins.
    /// </summary>
    /// <param name="setGrade">The setter's grade, in either scale.</param>
    /// <param name="votes">The other votes, as <see cref="DisputedGrade.GetScore(string?, IEnumerable{string}, bool)"/> takes them.</param>
    /// <param name="inBetween">Whether the wall allows grades like "6B+/6C", which then count as candidates.</param>
    /// <returns>The Font grade, or null while that is still the set grade, and without a set grade.</returns>
    public static string? CountsAs(string? setGrade, IEnumerable<string> votes, bool inBetween) =>
        CountsAs(setGrade, votes.Select(v => new FeltGrade(v)), inBetween);

    /// <summary>As <see cref="CountsAs(string?, IEnumerable{string}, bool)"/>, where a vote in a gym's level may reach further.</summary>
    /// <param name="setGrade">The setter's grade, in either scale.</param>
    /// <param name="votes">The other votes.</param>
    /// <param name="inBetween">Whether grades like "6B+/6C" count as candidates.</param>
    /// <returns>The Font grade, or null while that is still the set grade, and without a set grade.</returns>
    public static string? CountsAs(string? setGrade, IEnumerable<FeltGrade> votes, bool inBetween)
    {
        var score = DisputedGrade.GetScore(setGrade, votes, isFlash: false);
        if (score == 0)
        {
            return null;
        }

        var set = Score(setGrade);
        var nearest = GradeScoring.AllScores.Keys
            .Concat(inBetween ? InBetweenGrades.FontLadder.Where(InBetweenGrades.Is) : [])
            .OrderBy(g => Math.Abs(Score(g) - score))
            .ThenBy(g => Math.Abs(Score(g) - set))
            .First();

        // The set grade need not be a candidate (an in-between one on a wall that no longer allows them).
        var (off, setOff) = (Math.Abs(Score(nearest) - score), Math.Abs(set - score));
        return off < setOff ? nearest : null;
    }

    private static int Score(string? grade) => GradeScoring.GetScore(grade, isFlash: false);
}
