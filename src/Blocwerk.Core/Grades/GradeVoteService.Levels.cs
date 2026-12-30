// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Grades;

/// <summary>Votes in the levels of a gym with grades of its own.</summary>
public sealed partial class GradeVoteService
{
    /// <inheritdoc/>
    public Task<GradeVote> CastLevelAsync(Guid boulderId, int lap, Guid levelId, GradeSeen? seen, CancellationToken ct = default) =>
        SaveVoteAsync(boulderId, lap, seen, (db, boulder, setGrade) => ReadLevelAsync(db, boulder, levelId, setGrade, ct), ct);

    // The boulder's row is held, which a change of the table takes too: the level is as the vote is stored.
    private static async Task<(string Grade, GymGradeLevel? Level)> ReadLevelAsync(
        BlocwerkDbContext db, Boulder boulder, Guid levelId, string? setGrade, CancellationToken ct)
    {
        var levels = await SectionGrading.LoadForWallAsync(db, boulder.WallId, ct);
        var level = SectionGrading.Offered(levels, boulder.GradeLevelId)?.FirstOrDefault(l => l.Id == levelId)
            ?? throw new UserFacingException(GymGradeLevelService.ChangedMessage);
        return (GradeLevelRules.Felt(level, boulder.GradeLevelId, setGrade), level);
    }

    private static GradeLevelVotes LevelVotes(IReadOnlyList<GymGradeLevel> levels, Boulder boulder, GradeVoteTally tally, GradeVote? own)
    {
        var all = levels.OrderBy(l => GradeScoring.GetScore(l.CountsAs, isFlash: false)).ThenBy(l => l.IsRetired).ToList();
        var set = all.FirstOrDefault(l => l.Id == boulder.GradeLevelId);
        var counts = tally.Votes.Select(v => LevelOf(v)?.Id).OfType<Guid>().CountBy(id => id).ToDictionary();
        return new GradeLevelVotes(
            Named(set),
            all.Where(l => counts.ContainsKey(l.Id)).Select(l => new GradeLevelVote(l.Id, l.Name, counts[l.Id])).ToList(),
            Named(all.FirstOrDefault(l => l.Id == own?.LevelId)),
            Named(GradeLevelRules.Neighbour(all, set?.Id, -1)),
            Named(GradeLevelRules.Neighbour(all, set?.Id, 1)),
            all);

        // A vote by grade that agrees with the boulder's stands with its level, any other with the one that fits.
        GymGradeLevel? LevelOf(CountedGradeVote vote) => all.FirstOrDefault(l => l.Id == vote.LevelId)
            ?? (set is not null && CountedGradeVote.SameGrade(vote.Grade, tally.SetGrade) ? set : GradeLevelRules.Fit(all, vote.Grade, set?.Id));
    }

    private static GradeLevelName? Named(GymGradeLevel? level) => level is null ? null : new GradeLevelName(level.Id, level.Name);
}
