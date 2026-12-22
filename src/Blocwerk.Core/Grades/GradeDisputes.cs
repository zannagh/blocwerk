// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Grades;

/// <summary>
/// The disputed grades among some boulders, and the points a climb counts because of them. The set grade still chooses the
/// hardest send and the best number of laps everywhere; a dispute only changes how much that climb counts.
/// </summary>
public sealed class GradeDisputes
{
    /// <summary>No disputes: every climb counts its set grade.</summary>
    public static readonly GradeDisputes None = new([]);

    private readonly Dictionary<(Guid BoulderId, int Lap), List<string>> votes;

    private GradeDisputes(Dictionary<(Guid BoulderId, int Lap), List<string>> votes)
    {
        this.votes = votes;
    }

    /// <summary>Reads the disputes on the boulders of <paramref name="attempts"/>, in one query.</summary>
    /// <param name="db">Any context.</param>
    /// <param name="attempts">The log entries that will be scored.</param>
    public static async Task<GradeDisputes> LoadAsync(BlocwerkDbContext db, IEnumerable<Attempt> attempts)
    {
        var boulderIds = attempts.Select(a => a.BoulderId).Distinct().ToList();
        var counted = await GradeVoteQuery.CountedAsync(db, boulderIds, undecidedOnly: true);
        return new GradeDisputes(counted
            .GroupBy(v => (v.BoulderId, v.Lap))
            .Where(g => new GradeVoteTally(g.First().SetGrade, [.. g]).IsDisputed)
            .ToDictionary(g => g.Key, g => g.Select(v => v.Grade).ToList()));
    }

    /// <summary>The points of <paramref name="best"/>: the average of the votes while its grade is disputed.</summary>
    /// <param name="boulder">The boulder it was climbed on.</param>
    /// <param name="best">The entry that counts.</param>
    public int Points(Boulder boulder, BestAttempt best) =>
        best.Score > 0 && votes.TryGetValue((boulder.Id, LapGrades.LapFor(boulder.LapGrades, best.Laps)), out var given)
            ? DisputedGrade.GetScore(best.Grade, given, best.Type == AttemptType.Flash)
            : best.Score;
}
