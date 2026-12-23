// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>What the hangboard set tests share.</summary>
internal static class HangboardSetKit
{
    /// <summary>Noon, far from every midnight.</summary>
    public static readonly DateTimeOffset Noon = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    public static TrainingService Service(WallTestHarness h) =>
        new(h.DbContextFactory, h.CurrentUser, NullLogger<TrainingService>.Instance);

    public static HangboardSet Set(Guid key, double seconds, DateTimeOffset at, HangboardSession? before = null, int edge = 20) => new()
    {
        Key = key,
        FreshKey = Guid.NewGuid(),
        EdgeSizeMm = edge,
        AdditionalWeightKg = 0,
        Duration = TimeSpan.FromSeconds(seconds),
        At = at,
        SetsBefore = before?.Sets ?? 0,
        DurationBefore = before?.Duration ?? TimeSpan.Zero,
    };

    public static async Task<List<HangboardSession>> RowsAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return (await db.HangboardSessions.AsNoTracking().ToListAsync()).OrderBy(r => r.Timestamp).ToList();
    }

    public static async Task<List<Activity>> ActivitiesAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return (await db.Activities.AsNoTracking().ToListAsync()).OrderBy(a => a.StartedAt).ToList();
    }
}
