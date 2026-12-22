// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>Votes when two accounts become one.</summary>
public sealed class GradeVoteAccountTests
{
    [Fact]
    public async Task MergedAccounts_KeepOneVotePerBoulderAndLap_TheTargets()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A", ["6B"]);
        var (source, target) = (await s.ClimberAsync("source"), await s.ClimberAsync("target"));
        await s.LogAsync(source, laps: 2);
        await s.VoteAsync(source, "6B");
        await s.VoteAsync(source, "6C", lap: 2);
        await s.VoteAsync(target, "7A");

        await MergeAsync(h, source, target);

        await using var db = h.CreateContext();
        var votes = await db.GradeVotes.OrderBy(v => v.Lap).ToListAsync();
        Assert.Equal([(target.Id, 1, "7A"), (target.Id, 2, "6C")], votes.Select(v => (v.UserId, v.Lap, v.Grade)));
    }

    private static Task MergeAsync(WallTestHarness h, Entities.User source, Entities.User target) =>
        new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);
}
