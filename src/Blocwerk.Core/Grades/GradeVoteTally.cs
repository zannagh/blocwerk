// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Grades;

/// <summary>The votes on one grade of a boulder, added up.</summary>
/// <param name="SetGrade">The set grade, or null.</param>
/// <param name="Votes">The votes that count, of one boulder and one number of laps.</param>
internal sealed record GradeVoteTally(string? SetGrade, IReadOnlyList<CountedGradeVote> Votes)
{
    /// <summary>Whether somebody disagrees and nobody has decided yet. Never without a set grade: there is nothing to dispute.</summary>
    public bool IsDisputed => GradeScoring.GetScore(SetGrade, isFlash: false) > 0 && Votes.Any(v => v.Disagrees);

    private bool OpenTop => Votes.Any(v => v.OpenTop);

    /// <summary>
    /// The average in points: of the votes and the set grade, or of the votes alone where the gym says only "at least" that grade.
    /// </summary>
    /// <param name="isFlash">Whether the climb was flashed.</param>
    public int Score(bool isFlash) => OpenTop
        ? DisputedGrade.GetOpenTopScore(SetGrade, Votes.Select(v => v.Grade), isFlash)
        : DisputedGrade.GetScore(SetGrade, Votes.Select(v => new FeltGrade(v.Grade, v.Reach)), isFlash);

    /// <summary>The Font grade an ascent counts as, or null while that is still the set grade.</summary>
    /// <param name="inBetween">Whether grades like "6B+/6C" count as candidates.</param>
    public string? CountsAs(bool inBetween) => DisputedGradeLabel.Nearest(SetGrade, Score(isFlash: false), inBetween);

    /// <summary>The votes per grade, easiest first. No names.</summary>
    public IReadOnlyList<(string Grade, int Count)> Counts() => Votes
        .GroupBy(v => v.Grade)
        .OrderBy(g => GradeScoring.GetScore(g.Key, isFlash: false))
        .Select(g => (g.Key, g.Count()))
        .ToList();

    /// <summary>
    /// The one grade that stands for the disagreement where only one can be shown: the one most people gave, on a tie the
    /// nearest to the set grade, then the newest.
    /// </summary>
    /// <returns>The votes for that grade, oldest first, or empty when nobody disagrees.</returns>
    public IReadOnlyList<CountedGradeVote> Leading()
    {
        var set = GradeScoring.GetScore(SetGrade, isFlash: false);
        return Votes
            .Where(v => v.Disagrees)
            .GroupBy(v => v.Grade)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => set == 0 ? 0 : Math.Abs(GradeScoring.GetScore(g.Key, isFlash: false) - set))
            .ThenByDescending(g => g.Max(v => v.UpdatedAt))
            .Select(g => g.OrderBy(v => v.CreatedAt).ThenBy(v => v.Id).ToList())
            .FirstOrDefault() ?? [];
    }
}
