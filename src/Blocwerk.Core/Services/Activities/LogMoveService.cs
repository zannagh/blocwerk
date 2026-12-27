// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.Activities;

/// <summary>
/// One transaction per move. The old activity's row is taken first (as deleting an activity does), so a climb logged into it
/// meanwhile waits or comes first, and an emptied activity is never removed under a climb that has just joined it. The
/// target activity is only widened: it is saved through its revision, so it needs no lock of its own.
/// </summary>
public sealed partial class LogMoveService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ILogger<LogMoveService> logger,
    IKioskContext? kiosk = null) : ILogMoveService
{
    /// <summary>The refusal of a time after now.</summary>
    public const string FutureMessage = "A climb cannot be moved into the future.";

    /// <summary>The refusal of a time before <see cref="Earliest"/>.</summary>
    public const string TooEarlyMessage = "A climb cannot be moved to before 2000.";

    /// <summary>The refusal of a day on which the boulder did not hang.</summary>
    public const string NotThereMessage = "This boulder was not there on that day.";

    /// <summary>The refusal of a boulder the caller cannot see any more (a wall left, a section closed).</summary>
    public const string BoulderGoneMessage = "Boulder not found";

    /// <summary>The earliest time a climb can be moved to.</summary>
    public static readonly DateTimeOffset Earliest = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    // A phone's clock is never exact: "now" on it may be a little after the server's.
    private static readonly TimeSpan Skew = TimeSpan.FromMinutes(1);

    // A log whose activity changed between reading and locking, or a save that lost to a newer revision, is tried again;
    // after a third time in a row the climber is asked to try again.
    private const int Tries = 3;

    /// <inheritdoc />
    public Task<LogMoved?> MoveAttemptAsync(Guid attemptId, LogTime to, CancellationToken ct = default) =>
        MoveAsync("LogMove.Attempt", (db, userId) => AttemptLog.FindAsync(db, attemptId, userId, ct), to, ct);

    /// <inheritdoc />
    public Task<LogMoved?> MoveAscentAsync(Guid ascentId, LogTime to, CancellationToken ct = default) =>
        MoveAsync("LogMove.Ascent", (db, userId) => AscentLog.FindAsync(db, ascentId, userId, ct), to, ct);

    private async Task<LogMoved?> MoveAsync(
        string operation, Func<BlocwerkDbContext, Guid, Task<IMovableLog?>> find, LogTime to, CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Moving a climb");
        using var op = BlocwerkMetrics.TimeOperation(operation);
        try
        {
            var user = await currentUser.GetCurrentUserAsync();
            Exception? lost = null;
            for (var tried = 1; tried <= Tries; tried++)
            {
                try
                {
                    if (await MoveOnceAsync(find, user.Id, to, ct) is (true, var moved))
                    {
                        return moved;
                    }
                }
                catch (DbUpdateConcurrencyException ex)
                {
                    // The entry's revision moved under the save (a tap or a Health write that could not be rebased):
                    // nothing was committed, so the whole move is tried again on what is stored now.
                    lost = ex;
                }
            }

            throw new LogMoveConflictException(lost);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    // Not done when the log moved to another activity between being read and its activity being locked: tried again.
    private async Task<(bool Done, LogMoved? Moved)> MoveOnceAsync(
        Func<BlocwerkDbContext, Guid, Task<IMovableLog?>> find, Guid userId, LogTime to, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = userId;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await find(db, userId) is not { } log)
        {
            return (true, null);
        }

        var oldId = log.ActivityId;
        var old = oldId is { } id ? await ActivityLock.OwnAsync(db, id, userId, ct) : null;
        await log.ReloadAsync(ct);
        if (log.ActivityId != oldId || (oldId is not null && old is null))
        {
            return (false, null);
        }

        var zone = await PersonDay.ZoneOfAsync(db, userId);
        var from = log.Time;
        var moved = await MoveLogAsync(db, log, to, zone, ct);
        var target = await TargetAsync(db, log, moved, userId, ct);
        log.ActivityId = target.ActivityId;
        await db.SaveChangesAsync(ct);
        var removed = old is not null && old.Id != target.ActivityId && await RemoveIfEmptyAsync(db, old, ct);
        await transaction.CommitAsync(ct);

        logger.LogInformation(
            "Climb {LogId} moved by {UserId} into activity {ActivityId}; the one it left was removed: {Removed}",
            log.Id, userId, target.ActivityId, removed);
        var message = LogMoveMessage.For(
            PersonDay.Of(moved, zone), target.Place, removed ? PersonDay.Of(old!.StartedAt, zone) : null, PersonDay.Of(DateTimeOffset.UtcNow, zone));
        return (true, new LogMoved(log.Id, from, log.Time, target.ActivityId, target.SessionId, removed, message));
    }

    // Puts the new time on the log, after checking it; returns the instant it now stands for.
    private static async Task<DateTimeOffset> MoveLogAsync(
        BlocwerkDbContext db, IMovableLog log, LogTime to, TimeZoneInfo zone, CancellationToken ct)
    {
        var instant = to.IsWallClock ? PersonDay.At(to.Stored.DateTime, zone) : to.Stored.ToUniversalTime();
        if (instant > DateTimeOffset.UtcNow + Skew)
        {
            throw new UserFacingException(FutureMessage);
        }

        if (instant < Earliest)
        {
            throw new UserFacingException(TooEarlyMessage);
        }

        await log.EnsureThereAsync(db, PersonDay.Of(instant, zone), instant, zone, ct);
        log.SetTime(to, instant);
        return instant;
    }
}
