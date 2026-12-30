// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The votes on a grade as columns, easiest first: every grade somebody gave, and the set one as one vote, unless the gym says only "at least" that.</summary>
public static class GradeVoteColumns
{
    /// <summary>The columns of <paramref name="block"/>. Grades that read the same to the reader (5+ and 6A are both V2) share one.</summary>
    /// <param name="block">The votes on one grade.</param>
    /// <returns>The columns, easiest first.</returns>
    public static IReadOnlyList<GradeVoteColumn> Of(GradeVoteBlock block)
    {
        var votes = block.Votes.Select(v => (v.Grade, v.Label, v.Count));
        if (block is { OpenTop: false, SetGrade: { } set, SetLabel: { } label })
        {
            votes = votes.Append((set, label, 1));
        }

        return votes
            .GroupBy(v => v.Label)
            .OrderBy(g => g.Min(v => GradeScoring.GetScore(v.Grade, isFlash: false)))
            .Select(g => new GradeVoteColumn(
                g.Key,
                g.Sum(v => v.Count),
                !block.OpenTop && g.Key == block.SetLabel,
                g.Min(v => GradeScoring.GetScore(v.Grade, isFlash: false))))
            .ToList();
    }

    /// <summary>The columns in the gym's own levels, for whoever sees those: every level somebody gave, and the boulder's as one vote.</summary>
    /// <param name="levels">The votes in levels.</param>
    /// <returns>The columns, easiest first.</returns>
    public static IReadOnlyList<GradeVoteColumn> Of(GradeLevelVotes levels) => levels.All
        .Select(l => new GradeVoteColumn(
            l.Name,
            levels.Votes.Where(v => v.Id == l.Id).Sum(v => v.Count) + (l.Id == levels.Set?.Id ? 1 : 0),
            l.Id == levels.Set?.Id))
        .Where(c => c.Count > 0)
        .ToList();

    /// <summary>Where a score stands among the columns: after which one, and how far towards the next (0 to 1).</summary>
    /// <param name="columns">The columns, easiest first.</param>
    /// <param name="score">The score.</param>
    /// <returns>The column's index and the share of the way.</returns>
    public static (int Column, double Towards) Place(IReadOnlyList<GradeVoteColumn> columns, int score)
    {
        var at = 0;
        while (at < columns.Count - 1 && columns[at + 1].Score <= score)
        {
            at++;
        }

        if (at == columns.Count - 1 || score <= columns[at].Score)
        {
            return (at, 0);
        }

        return (at, (double)(score - columns[at].Score) / (columns[at + 1].Score - columns[at].Score));
    }

    /// <summary>The columns in words, for a screen reader.</summary>
    /// <param name="columns">The columns.</param>
    /// <returns>"6B+ 1, the setter's grade; 6C 2".</returns>
    public static string InWords(IEnumerable<GradeVoteColumn> columns) =>
        string.Join("; ", columns.Select(c => $"{c.Label} {c.Count}{(c.IsSet ? ", the setter's grade" : string.Empty)}"));
}
