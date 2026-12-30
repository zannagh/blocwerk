// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Plan;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A gym with a section and a setting plan, looked at on a clock the test turns.</summary>
internal sealed class SettingPlanKit(WallTestHarness h, SectionWorld world)
{
    public const string Berlin = "Europe/Berlin";

    public WallTestHarness Harness { get; } = h;

    public SectionWorld World { get; } = world;

    public SettingPlanClock Clock { get; } = new() { Now = DateTimeOffset.UtcNow };

    public IPushNotificationService Push { get; } = Substitute.For<IPushNotificationService>();

    /// <summary>A day far enough ahead that what the test adds now is older than its reset.</summary>
    public static DateOnly Ahead(int days = 3) => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(days);

    public static async Task<SettingPlanKit> CreateAsync(WallTestHarness h) => new(h, await SectionKit.WorldAsync(h));

    public static DateTimeOffset Moment(DateOnly day, string zone = Berlin) =>
        SettingPlanTime.ResetMoment(day, SettingPlanTime.Zone(zone)!);

    public SettingPlanService As(User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(Task.FromResult(who));
        return new SettingPlanService(Harness.DbContextFactory, current, Clock);
    }

    public Task SetAsync(DateOnly day, string zone = Berlin) =>
        As(World.Moderator).SetAsync(World.GymId, [World.SectionId], day, timeZoneId: zone);

    public SettingPlanRunner Runner() =>
        new(Harness.RootContextFactory, NullLogger<SettingPlanRunner>.Instance, Push, Clock);

    public Task RunAtAsync(DateTimeOffset now)
    {
        Clock.Now = now;
        return Runner().RunAsync();
    }

    public async Task<SectionResetPlan?> PlanAsync()
    {
        await using var db = Harness.CreateContext();
        return await db.SectionResetPlans.AsNoTracking().SingleOrDefaultAsync(p => p.SectionId == World.SectionId);
    }

    public async Task<bool> ArchivedAsync(Guid boulderId)
    {
        await using var db = Harness.CreateContext();
        return await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == boulderId).Select(b => b.IsArchived).SingleAsync();
    }

    public async Task AddedAtAsync(Guid boulderId, DateTimeOffset at)
    {
        await using var db = Harness.CreateContext();
        await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == boulderId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.CreatedAt, at));
    }
}
