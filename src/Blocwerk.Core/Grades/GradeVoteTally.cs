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

    /// <summary>The votes as they count towards the average.</summary>
    public IEnumerable<FeltGrade> Felt => Votes.Select(v => new FeltGrade(v.Grade, v.Reach));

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
