// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Activities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static Blocwerk.Core.Tests.HangboardSetKit;

namespace Blocwerk.Core.Tests;

/// <summary>A session a phone saves set by set, and the two ways to delete it from somewhere else: itself, or its whole activity.</summary>
internal static class TrainingDeletionScenario
{
    /// <summary>The phone sends what the session is after so many sets; null means that it is gone.</summary>
    public static async Task<(Guid Session, Guid Activity)?> SendAsync(WallTestHarness h, bool hangboard, Guid key, int sets)
    {
        if (hangboard)
        {
            var hang = await Service(h).SaveHangboardTotalsAsync(new HangboardTotals
            {
                Key = key, Revision = sets, Sets = sets, EdgeSizeMm = 20, AdditionalWeightKg = 0,
                Duration = TimeSpan.FromSeconds(10 * sets), StartedAt = Noon, LastSetAt = Noon,
            });
            return hang is null ? null : (hang.Id, hang.ActivityId!.Value);
        }

        var pull = await Service(h).SavePullupTotalsAsync(new PullupTotals
        {
            Key = key, Revision = sets, Sets = sets, Repetitions = 5 * sets, AdditionalWeightKg = 0, StartedAt = Noon, LastSetAt = Noon,
        });
        return pull is null ? null : (pull.Id, pull.ActivityId!.Value);
    }

    /// <summary>Deletes the session, or its activity, as the website's history does.</summary>
    public static async Task DeleteAsync(
        WallTestHarness h, bool hangboard, bool wholeActivity, (Guid Session, Guid Activity) saved, IDbContextFactory<BlocwerkDbContext>? contexts = null)
    {
        contexts ??= h.DbContextFactory;
        var training = new TrainingService(contexts, h.CurrentUser, NullLogger<TrainingService>.Instance);
        if (wholeActivity)
        {
            var activities = new ActivityDeletionService(contexts, h.CurrentUser, NullLogger<ActivityDeletionService>.Instance);
            Assert.True(await activities.DeleteAsync(saved.Activity));
        }
        else if (hangboard)
        {
            await training.DeleteHangboardSessionAsync(saved.Session);
        }
        else
        {
            await training.DeletePullupSessionAsync(saved.Session);
        }
    }

    public static Task ThrowAwayAsync(WallTestHarness h, bool hangboard, Guid key) =>
        hangboard ? Service(h).ThrowAwayHangboardAsync(key) : Service(h).ThrowAwayPullupsAsync(key);

    public static async Task<int> MarksAsync(WallTestHarness h, Guid key)
    {
        await using var db = h.CreateContext();
        return await db.DeviceWriteReceipts.CountAsync(r => r.ClientRequestId == key);
    }

    /// <summary>The next set brings nothing back, and one mark says why.</summary>
    public static async Task AssertStaysDeletedAsync(WallTestHarness h, bool hangboard, Guid key)
    {
        Assert.Null(await SendAsync(h, hangboard, key, 2));
        Assert.Empty(await RowsAsync(h));
        Assert.Empty(await PullupsAsync(h));
        Assert.Empty(await ActivitiesAsync(h));
        Assert.Equal(1, await MarksAsync(h, key));
    }
}
