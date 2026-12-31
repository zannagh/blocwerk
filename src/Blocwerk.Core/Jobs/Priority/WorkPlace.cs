// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Jobs.Priority;

/// <summary>Where a capture or a wall update stands in its worker's queue.</summary>
internal static class WorkPlace
{
    public static Task<DateTimeOffset> OfCaptureAsync(
        RootDbContextFactory factory, Guid captureId, TimeSpan step, ILogger logger, CancellationToken ct) =>
        PlaceAsync(
            factory,
            db => db.WallCaptures.IgnoreQueryFilters().Where(c => c.Id == captureId)
                .Select(c => new Work(c.WallId, c.CreatedByUserId, c.CreatedAt)),
            step, logger, ct);

    public static Task<DateTimeOffset> OfRefreshAsync(
        RootDbContextFactory factory, Guid refreshId, TimeSpan step, ILogger logger, CancellationToken ct) =>
        PlaceAsync(
            factory,
            db => db.WallRefreshes.IgnoreQueryFilters().Where(r => r.Id == refreshId)
                .Select(r => new Work(r.WallId, r.CreatedByUserId, r.CreatedAt)),
            step, logger, ct);

    /// <summary>A row that is gone, or cannot be read right now, goes by the time it is asked at: its worker sorts it out.</summary>
    private static async Task<DateTimeOffset> PlaceAsync(
        RootDbContextFactory factory, Func<BlocwerkDbContext, IQueryable<Work>> read, TimeSpan step, ILogger logger, CancellationToken ct)
    {
        try
        {
            await using var db = factory.CreateDbContext();
            if (await read(db).AsNoTracking().FirstOrDefaultAsync(ct) is not { } work)
            {
                return DateTimeOffset.UtcNow;
            }

            var priority = await JobPriorityLookup.ForAsync(db, work.WallId, work.AskedBy, ct);
            return JobPriority.SortAt(work.CreatedAt, priority, step);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not read a work item's priority; it goes by age");
            return DateTimeOffset.UtcNow;
        }
    }

    private sealed record Work(Guid WallId, Guid AskedBy, DateTimeOffset CreatedAt);
}
