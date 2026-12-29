// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Levels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What the tests of a gym's own grades share.</summary>
internal static class GradeLevelKit
{
    public static GymGradeLevelService LevelsAs(WallTestHarness h, User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GymGradeLevelService(h.DbContextFactory, current, NullLogger<GymGradeLevelService>.Instance);
    }

    /// <summary>Saves over the table as it is now.</summary>
    public static async Task<IReadOnlyList<GradeLevelChange>> SaveNowAsync(
        this GymGradeLevelService service, Guid gymId, IReadOnlyList<GradeLevelRow> rows) =>
        await service.SaveAsync(gymId, rows, (await service.GetAsync(gymId)).Stamp);

    public static async Task SwitchOnNowAsync(
        this GymGradeLevelService service, Guid gymId, bool exact, IReadOnlyDictionary<Guid, Guid>? corrections = null) =>
        await service.SwitchOnAsync(gymId, exact, (await service.GetAsync(gymId)).Stamp, corrections);

    /// <summary>Switches the eight levels on, every grade so far the boulders' own, and gives their ids by name.</summary>
    public static async Task<Dictionary<string, Guid>> EightOnAsync(WallTestHarness h, Guid gymId, User who)
    {
        var table = LevelsAs(h, who);
        await table.SaveNowAsync(gymId, GradeLevelRules.Eight);
        await table.SwitchOnNowAsync(gymId, true);
        return (await table.GetAsync(gymId)).Levels.ToDictionary(l => l.Name, l => l.Id);
    }

    /// <summary>The stored table as rows, to save again with a change.</summary>
    public static async Task<List<GradeLevelRow>> RowsAsync(GymGradeLevelService service, Guid gymId) =>
        (await service.GetAsync(gymId)).Levels.Where(l => !l.IsRetired)
            .Select(l => new GradeLevelRow(l.Id, l.Name, l.From, l.To, l.CountsAs)).ToList();

    public static async Task<Boulder> BoulderAsync(WallTestHarness h, Guid boulderId)
    {
        await using var db = h.CreateContext();
        return await db.Boulders.IgnoreQueryFilters().AsNoTracking().SingleAsync(b => b.Id == boulderId);
    }

    public static async Task GradeAsync(WallTestHarness h, Guid boulderId, string grade)
    {
        await using var db = h.CreateContext();
        await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == boulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.Grade, grade));
    }
}
