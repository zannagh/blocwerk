// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>Imported climbs survive an account merge: they move to the account that stays, each climb once.</summary>
public sealed class AccountMergeImportedClimbsTests
{
    private static readonly DateTimeOffset Day = new(2026, 11, 3, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public Task Merge_KeepsEveryImportedClimbOnce_Sqlite() => BothImportedAsync(new WallTestHarness());

    [PostgresFact]
    public Task Merge_KeepsEveryImportedClimbOnce_Postgres() => BothImportedAsync(new WallTestHarness(PostgresTestDatabase.Create()));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyOneAccountImported_NothingIsLost(bool sourceImported)
    {
        using var h = new WallTestHarness();
        var (source, target) = (await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"));
        var activity = await ImportAsync(h, sourceImported ? source : target, ("a", "7A"), ("b", null));

        await MergeAsync(h, source, target);

        await using var db = h.CreateContext();
        var climbs = await db.ExternalAscents.OrderBy(a => a.ExternalId).ToListAsync();
        Assert.Equal([("a", "7A"), ("b", null)], climbs.Select(a => (a.ExternalId, a.MappedGrade)));
        Assert.All(climbs, a => Assert.Equal((target.Id, activity), (a.UserId, a.ActivityId)));
        Assert.Equal(target.Id, (await db.Activities.SingleAsync()).UserId);
    }

    [Fact]
    public async Task ADoubledSessionThePersonTimed_Stays()
    {
        using var h = new WallTestHarness();
        var (source, target) = (await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"));
        var timed = await ImportAsync(h, source, ("a", "7A"));
        await ImportAsync(h, target, ("a", "7A"));
        await using (var db = h.CreateContext())
        {
            (await db.Activities.SingleAsync(a => a.Id == timed)).DurationMinutes = 90;
            await db.SaveChangesAsync();
        }

        await MergeAsync(h, source, target);

        await using var after = h.CreateContext();
        Assert.Single(await after.ExternalAscents.ToListAsync());
        Assert.Equal(target.Id, (await after.Activities.SingleAsync(a => a.Id == timed)).UserId);
    }

    [Fact]
    public async Task DeletedClimbsAndGivenGrades_MoveToo_ButNeverForAClimbTheAccountStillHas()
    {
        using var h = new WallTestHarness();
        var (source, target) = (await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"));
        await ImportAsync(h, source, ("a", "7A"));
        await ImportAsync(h, target, ("b", "6A"));
        await using (var db = h.CreateContext())
        {
            db.DeletedExternalAscents.AddRange(Deleted(source, "b"), Deleted(source, "c"), Deleted(source, "d"), Deleted(target, "a"), Deleted(target, "c"));
            db.UserGradeMappings.AddRange(Given(source, "red", "6B"), Given(source, "blue", "7B"), Given(target, "red", "6C"));
            await db.SaveChangesAsync();
        }

        await MergeAsync(h, source, target);

        await using var after = h.CreateContext();
        Assert.Equal(["a", "b"], await after.ExternalAscents.Where(a => a.UserId == target.Id).Select(a => a.ExternalId).OrderBy(i => i).ToListAsync());
        Assert.Equal(["c", "d"], await after.DeletedExternalAscents.Where(a => a.UserId == target.Id).Select(a => a.ExternalId).OrderBy(i => i).ToListAsync());
        Assert.Equal(
            [("blue", "7B"), ("red", "6C")],
            (await after.UserGradeMappings.OrderBy(m => m.RawGradeKey).ToListAsync()).Select(m => (m.RawGradeKey, m.FontGrade)));
    }

    private static async Task BothImportedAsync(WallTestHarness harness)
    {
        using var h = harness;
        var (source, target) = (await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"));
        var doubled = await ImportAsync(h, source, ("both", "7A"), ("both-graded-here", "6C"));
        var own = await ImportAsync(h, source, ("source-only", "7B"));
        var kept = await ImportAsync(h, target, ("both", "7A"), ("both-graded-here", null), ("target-only", "6A"));

        await MergeAsync(h, source, target);

        await using var db = h.CreateContext();
        var climbs = await db.ExternalAscents.ToListAsync();
        Assert.All(climbs, a => Assert.Equal((target.Id, false), (a.UserId, a.NeedsGradeMapping)));
        Assert.Equal(
            [("both", "7A", kept), ("both-graded-here", "6C", kept), ("source-only", "7B", own), ("target-only", "6A", kept)],
            climbs.OrderBy(a => a.ExternalId, StringComparer.Ordinal).Select(a => (a.ExternalId, a.MappedGrade, a.ActivityId!.Value)));
        Assert.False(await db.Activities.AnyAsync(a => a.Id == doubled));
        Assert.Equal(2, await db.Activities.CountAsync(a => a.UserId == target.Id));
    }

    private static Task MergeAsync(WallTestHarness h, User source, User target) =>
        new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);

    private static async Task<Guid> ImportAsync(WallTestHarness h, User user, params (string Id, string? Grade)[] climbs)
    {
        await using var db = h.CreateContext();
        var activity = new Activity { UserId = user.Id, StartedAt = Day, LastEventAt = Day };
        db.Activities.Add(activity);
        db.ExternalAscents.AddRange(climbs.Select(c => new ExternalAscent
        {
            UserId = user.Id,
            ExternalId = c.Id,
            ClimbName = c.Id,
            MappedGrade = c.Grade,
            NeedsGradeMapping = c.Grade is null,
            LoggedAt = Day,
            ActivityId = activity.Id,
        }));
        await db.SaveChangesAsync();
        return activity.Id;
    }

    private static DeletedExternalAscent Deleted(User user, string id) => new() { UserId = user.Id, ExternalId = id };

    private static UserGradeMapping Given(User user, string raw, string grade) => new() { UserId = user.Id, RawGradeKey = raw, FontGrade = grade };
}
