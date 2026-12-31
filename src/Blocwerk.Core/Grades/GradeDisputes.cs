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

    private readonly Dictionary<(Guid BoulderId, int Lap), GradeVoteTally> votes;

    private GradeDisputes(Dictionary<(Guid BoulderId, int Lap), GradeVoteTally> votes)
    {
        this.votes = votes;
    }

    /// <summary>Reads the disputes on the boulders of <paramref name="attempts"/>, in one query.</summary>
    /// <param name="db">Any context.</param>
    /// <param name="attempts">The log entries that will be scored.</param>
    public static async Task<GradeDisputes> LoadAsync(BlocwerkDbContext db, IEnumerable<Attempt> attempts)
    {
        var boulderIds = attempts.Select(a => a.BoulderId).Distinct().ToList();
        return Of(await GradeVoteQuery.CountedAsync(db, boulderIds, undecidedOnly: true));
    }

    /// <summary>Each dispute with the grade it counts as now.</summary>
    /// <param name="inBetween">Whether the wall allows in-between grades.</param>
    public IReadOnlyList<GradeDispute> CountedAs(bool inBetween) => votes
        .Select(d => new GradeDispute(
            d.Key.BoulderId,
            d.Key.Lap,
            d.Value.SetGrade!,
            d.Value.CountsAs(inBetween)))
        .OrderBy(d => d.BoulderId)
        .ThenBy(d => d.Lap)
        .ToList();

    /// <summary>The points of <paramref name="best"/>: the average of the votes while its grade is disputed.</summary>
    /// <param name="boulder">The boulder it was climbed on.</param>
    /// <param name="best">The entry that counts.</param>
    public int Points(Boulder boulder, BestAttempt best)
    {
        if (best.Score <= 0)
        {
            return best.Score;
        }

        var (lap, flash) = (LapGrades.LapFor(boulder.LapGrades, best.Laps), best.Type == AttemptType.Flash);
        if (votes.TryGetValue((boulder.Id, lap), out var given))
        {
            return given.Score(flash);
        }

        var at = (2 * (lap - 1)) + (flash ? 1 : 0);
        return boulder.KeptPoints is { } kept && at < kept.Count && kept[at] > 0 ? kept[at] : best.Score;
    }

    /// <summary>What <see cref="Boulder.KeptPoints"/> has to hold for the disputed among these boulders, as they stand now.</summary>
    internal static async Task<IReadOnlyDictionary<Guid, List<int>>> ToKeepAsync(
        BlocwerkDbContext db, IReadOnlyCollection<Guid> boulderIds, CancellationToken ct)
    {
        var disputed = Of(await GradeVoteQuery.CountedAsync(db, boulderIds, undecidedOnly: true, ct)).votes;
        return disputed.GroupBy(d => d.Key.BoulderId).ToDictionary(
            boulder => boulder.Key,
            boulder => Enumerable.Range(1, boulder.Max(d => d.Key.Lap))
                .SelectMany(lap => disputed.TryGetValue((boulder.Key, lap), out var tally)
                    ? new[] { tally.Score(isFlash: false), tally.Score(isFlash: true) }
                    : [0, 0])
                .ToList());
    }

    /// <summary>Reads the disputes on every boulder of a wall, in one query. The caller checks who may see them.</summary>
    /// <param name="db">Any context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancels the read.</param>
    internal static async Task<GradeDisputes> LoadForWallAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        Of(await GradeVoteQuery.CountedOnWallAsync(db, wallId, undecidedOnly: true, ct));

    private static GradeDisputes Of(IEnumerable<CountedGradeVote> counted) => new(counted
        .GroupBy(v => (v.BoulderId, v.Lap))
        .Select(g => (g.Key, Tally: new GradeVoteTally(g.First().SetGrade, [.. g])))
        .Where(d => d.Tally.IsDisputed)
        .ToDictionary(d => d.Key, d => d.Tally));
}
