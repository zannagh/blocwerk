// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Jobs.Priority;

/// <summary>
/// Where a capture or a wall update stands in its worker's queue: by when it was put in line (not by how old its row is:
/// an old capture trained again waits like any new work), moved ahead by the priority of who asked and of its wall.
/// </summary>
internal static class WorkPlace
{
    public static Task<DateTimeOffset> OfCaptureAsync(
        RootDbContextFactory factory, Guid captureId, WorkTicket ticket, TimeSpan step, ILogger logger, CancellationToken ct) =>
        PlaceAsync(
            factory,
            db => db.WallCaptures.IgnoreQueryFilters().Where(c => c.Id == captureId)
                .Select(c => new Work(c.WallId, c.CreatedByUserId)),
            ticket, step, logger, ct);

    public static Task<DateTimeOffset> OfRefreshAsync(
        RootDbContextFactory factory, Guid refreshId, WorkTicket ticket, TimeSpan step, ILogger logger, CancellationToken ct) =>
        PlaceAsync(
            factory,
            db => db.WallRefreshes.IgnoreQueryFilters().Where(r => r.Id == refreshId)
                .Select(r => new Work(r.WallId, r.CreatedByUserId)),
            ticket, step, logger, ct);

    /// <summary>A row that is gone, or cannot be read right now, goes by its time in line alone: its worker sorts it out.</summary>
    private static async Task<DateTimeOffset> PlaceAsync(
        RootDbContextFactory factory,
        Func<BlocwerkDbContext, IQueryable<Work>> read,
        WorkTicket ticket,
        TimeSpan step,
        ILogger logger,
        CancellationToken ct)
    {
        try
        {
            await using var db = factory.CreateDbContext();
            if (await read(db).AsNoTracking().FirstOrDefaultAsync(ct) is not { } work)
            {
                return ticket.QueuedAt;
            }

            var priority = await JobPriorityLookup.ForAsync(db, work.WallId, ticket.AskedBy ?? work.StartedBy, ct);
            return JobPriority.SortAt(ticket.QueuedAt, priority, step);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not read a work item's priority; it goes by its time in line");
            return ticket.QueuedAt;
        }
    }

    private sealed record Work(Guid WallId, Guid StartedBy);
}
