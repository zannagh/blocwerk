// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using static Blocwerk.Core.Tests.Gyms.SettingPlanKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>On a real database, where two servers and a person can be at the same section at once.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresSettingPlanTests
{
    [PostgresFact]
    public async Task TwoLooksAtOnce_ResetOnce_AndTellOnce()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var k = await CreateAsync(h);
        var day = Ahead();
        await k.SetAsync(day);

        k.Clock.Now = Moment(day.AddDays(-1)).AddHours(5);
        await Task.WhenAll(k.Runner().RunAsync(), k.Runner().RunAsync());
        await k.Push.ReceivedWithAnyArgs(1).NotifyResetTomorrowAsync(default, default, default!, default, default!);

        k.Clock.Now = Moment(day);
        await Task.WhenAll(k.Runner().RunAsync(), k.Runner().RunAsync());

        Assert.True(await k.ArchivedAsync(k.World.BoulderId));
        Assert.Single(await SectionOpenEditingTests.LogAsync(h, k.World.GymId), e => e.Type == GymLogType.SectionReset);
    }

    [PostgresFact]
    public async Task ADateMovedWhileTheResetWaitsForTheLock_Counts()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var k = await CreateAsync(h);
        var day = Ahead();
        await k.SetAsync(day);
        k.Clock.Now = Moment(day);

        await using var db = h.CreateContext();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await GymRoleLock.TakeAsync(db, [k.World.GymId]);
        var run = Task.Run(() => k.Runner().RunAsync());
        await Task.Delay(TimeSpan.FromSeconds(1));
        Assert.False(run.IsCompleted);
        var later = day.AddDays(7);
        await db.SectionResetPlans.ExecuteUpdateAsync(s => s.SetProperty(p => p.Day, later));
        await transaction.CommitAsync();
        await run;

        Assert.False(await k.ArchivedAsync(k.World.BoulderId));
        Assert.Equal(later, (await k.PlanAsync())!.Day);
    }
}
