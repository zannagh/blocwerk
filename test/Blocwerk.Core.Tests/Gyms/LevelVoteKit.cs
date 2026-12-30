// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Levels;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A gym with levels of its own on, and climbers who logged a boulder there.</summary>
internal static class LevelVoteKit
{
    /// <summary>The eight levels on, the world's boulder at 6B in level 5: its own grade, or only the level's.</summary>
    public static async Task<(SectionWorld World, GymGradeLevelService Table, Dictionary<string, Guid> Levels)> OnAsync(
        WallTestHarness h, bool exact = false)
    {
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6B");
        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        await table.SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        await table.SwitchOnNowAsync(w.GymId, exact);
        return (w, table, (await table.GetAsync(w.GymId)).Levels.ToDictionary(l => l.Name, l => l.Id));
    }

    public static async Task<User> ClimberAsync(WallTestHarness h, Guid boulderId, string name)
    {
        var climber = await GymKit.AccountAsync(h, name);
        await new ClimberKit(h, climber).Attempts.LogAttemptAsync(boulderId, AttemptType.Send);
        return climber;
    }

    public static async Task<List<GradeVote>> VotesAsync(WallTestHarness h, Guid boulderId)
    {
        await using var db = h.CreateContext();
        return await db.GradeVotes.IgnoreQueryFilters().AsNoTracking().Where(v => v.BoulderId == boulderId).ToListAsync();
    }
}
