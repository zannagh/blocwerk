using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services.Sessions;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public interface IAttemptService
{
    /// <summary>
    /// Logs an attempt. Pass a stable <paramref name="clientRequestId"/> when the call may
    /// be replayed from an offline queue: a second call with the same id returns the row
    /// already stored instead of logging the attempt twice. Pass <paramref name="timestamp"/>
    /// to backdate the attempt to a chosen time instead of "now", and <paramref name="startsSession"/> false when that
    /// time is not a real instant (the backdate form's local wall-clock time), so it says nothing about climbing now.
    /// <paramref name="timeIsWallClock"/> stores that fact (<see cref="Attempt.TimeIsWallClock"/>), so the climb's day is
    /// shown as picked.
    /// <paramref name="laps"/> is the number of finished laps of a send or flash on a circuit; it is left out of any
    /// other entry, so one queued before the setter took the lap grades away is still logged.
    /// </summary>
    Task<Attempt> LogAttemptAsync(
        Guid boulderId,
        AttemptType type,
        string? notes = null,
        Guid? clientRequestId = null,
        DateTimeOffset? timestamp = null,
        bool startsSession = true,
        bool timeIsWallClock = false,
        int? laps = null);

    /// <summary>
    /// Logs a climb into one of the caller's ended sessions, usually one added afterwards (<paramref name="pastSessionId"/>): on a boulder of
    /// its wall, or of its gym that hung on its day, archived since or not. It takes the session's day: its start plus the
    /// time since it was opened for logging, held inside its window, and always after the climb logged into it before, so
    /// two Attempts are two and keep their order. No live session starts and nobody is notified. The same
    /// <paramref name="clientRequestId"/> again returns the row already stored.
    /// </summary>
    Task<Attempt> LogPastAttemptAsync(Guid boulderId, AttemptType type, Guid pastSessionId, Guid? clientRequestId = null, int? laps = null);

    /// <summary>
    /// Whether <see cref="LogPastAttemptAsync"/> would take a climb on this boulder into this session: one of its wall, or of its
    /// gym that hung on its day. The buttons say beforehand that a tick on a boulder set later counts for today.
    /// </summary>
    Task<bool> FitsPastSessionAsync(Guid boulderId, Guid pastSessionId);

    Task<List<Attempt>> GetAttemptsForBoulderAsync(Guid boulderId);

    Task<List<Attempt>> GetMyAttemptsAsync(Guid? wallId = null);

    Task DeleteAttemptAsync(Guid attemptId);

    Task<AttemptSummary> GetBoulderSummaryForUserAsync(Guid boulderId);

    /// <summary>
    /// True when someone other than the boulder's owner has sent or flashed it. Used to gate
    /// full edits: once another climber has completed a boulder, only its name and grade may
    /// change, so a revise cannot pull the holds out from under an existing ascent.
    /// </summary>
    Task<bool> HasBeenSentByOthersAsync(Guid boulderId, Guid ownerId);
}

public record AttemptSummary(int TotalAttempts, bool HasSent, bool HasFlashed);

public partial class AttemptService : IAttemptService
{
    /// <summary>
    /// Thrown by <see cref="LogAttemptAsync"/> when the boulder is still a draft: nobody can log an
    /// attempt, send or flash on it until it is published. Exposed as a const so the offline and API
    /// controllers can classify it as a permanent (non-retryable) rejection without the strings
    /// drifting apart — mirrors <see cref="BoulderService.SentByOthersRevisionMessage"/>.
    /// </summary>
    public const string DraftNotLoggableMessage =
        "This boulder is a draft; it can't be logged until it is published";

    private readonly IDbContextFactory<BlocwerkDbContext> _dbContextFactory;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILogger<AttemptService> _logger;
    private readonly IPushNotificationService? _pushNotificationService;
    private readonly SessionAutoStart? _sessionAutoStart;

    public AttemptService(
        IDbContextFactory<BlocwerkDbContext> dbContextFactory,
        ICurrentUserService currentUserService,
        ILogger<AttemptService> logger,
        IPushNotificationService? pushNotificationService = null,
        SessionAutoStart? sessionAutoStart = null)
    {
        _dbContextFactory = dbContextFactory;
        _currentUserService = currentUserService;
        _logger = logger;
        _pushNotificationService = pushNotificationService;
        _sessionAutoStart = sessionAutoStart;
    }

    public async Task<Attempt> LogAttemptAsync(
        Guid boulderId,
        AttemptType type,
        string? notes = null,
        Guid? clientRequestId = null,
        DateTimeOffset? timestamp = null,
        bool startsSession = true,
        bool timeIsWallClock = false,
        int? laps = null)
    {
        ClientRequestIds.EnsureValid(clientRequestId);
        if (laps is < 1 or > LapGrades.MaxLoggedLaps)
        {
            throw new ArgumentOutOfRangeException(nameof(laps), $"laps must be between 1 and {LapGrades.MaxLoggedLaps}.");
        }

        using var op = BlocwerkMetrics.TimeOperation("Attempt.Log");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // Boulder carries no query filter of its own, so the id alone used to let ANY signed-in caller tick ANY
            // boulder in the installation. Reaching through to db.Walls puts the write under the membership filter (and
            // the kiosk wall gate, so a kiosk acting as a member ticks only on its wall). A non-member gets the same
            // "Boulder not found" as a missing boulder, so the refusal says nothing about whether the boulder exists.
            await GymClimberAccess.OpenForBoulderAsync(db, boulderId, user.Id, SectionAccess.TakePart);
            var boulder = await db.Boulders
                .Where(b => db.Walls.Any(w => w.Id == b.WallId))
                .FirstOrDefaultAsync(b => b.Id == boulderId);
            if (boulder is null)
            {
                _logger.LogWarning("Cannot log attempt: boulder {BoulderId} not found for {UserId}", boulderId, user.Id);
                throw new InvalidOperationException(
                    await BoulderMemberGuard.ReadsInGymAsync(db, boulderId, user.Id) ? GymClimberAccess.NotNow : "Boulder not found");
            }

            // A draft is visible to every wall member but not climbable: block all logging (attempt,
            // send, flash) at this single service choke point until the boulder is published. Thrown
            // as a permanent rejection so the offline queue drops the entry rather than poisoning the
            // FIFO with an action that can never succeed while the boulder is a draft.
            if (boulder.IsDraft)
            {
                _logger.LogWarning("Cannot log attempt: boulder {BoulderId} is still a draft ({UserId})", boulderId, user.Id);
                throw new InvalidOperationException(DraftNotLoggableMessage);
            }

            if (clientRequestId.HasValue)
            {
                // The caller's own earlier send of this request only: an id is unique per user, not across users.
                var replayed = await db.Attempts
                    .FirstOrDefaultAsync(a => a.UserId == user.Id && a.ClientRequestId == clientRequestId.Value);

                if (replayed != null)
                {
                    return replayed;
                }
            }

            // Debounce accidental double-logs: the same user logging the same action (Type) on the
            // same boulder within a 60s window is treated as a duplicate and silently ignored. Keyed
            // on user+boulder+type+laps, so a corrected number of laps is an entry of its own, and an
            // Attempt followed by a Send is NOT debounced against each other. The window is measured in REAL time: it anchors on the caller-supplied
            // timestamp (the moment of the tap, threaded through even from the offline queue) and
            // only falls back to "now" when none is given. That is what lets an offline batch of
            // same-type attempts logged minutes apart all persist on reconnect — each carries its
            // own real tap time, so only taps genuinely within 60s of each other collapse.
            var pickedTime = timestamp.HasValue && timeIsWallClock;
            var effectiveTimestamp = timestamp is not { } when
                ? DateTimeOffset.UtcNow
                : pickedTime ? new DateTimeOffset(when.DateTime, TimeSpan.Zero) : when.ToUniversalTime();
            var countedLaps = boulder.LapGrades is { Count: > 0 } && type >= AttemptType.Send ? laps : null;
            var lapsOrOne = countedLaps ?? 1;
            var duplicate = await db.Attempts
                .FirstOrDefaultAsync(a =>
                    a.UserId == user.Id
                    && a.BoulderId == boulderId
                    && a.Type == type
                    && (a.Laps ?? 1) == lapsOrOne
                    && a.Timestamp >= effectiveTimestamp.AddSeconds(-60)
                    && a.Timestamp <= effectiveTimestamp.AddSeconds(60));

            if (duplicate != null)
            {
                return duplicate;
            }

            var attempt = new Attempt
            {
                BoulderId = boulderId,
                UserId = user.Id,
                Type = type,
                Laps = countedLaps,
                Notes = notes,
                ClientRequestId = clientRequestId,
                Timestamp = effectiveTimestamp,
                TimeIsWallClock = pickedTime,
            };

            // Group the attempt into a training activity (created/extended in this same context, so
            // it commits atomically with the attempt). The boulder's wall becomes the activity's wall; a climb in a
            // gym's section gives it none, like a climb logged there by grade.
            attempt.ActivityId = await ActivityGrouping.ResolveActivityIdAsync(
                db, user.Id, attempt.Timestamp, db.OpenSectionId == boulder.WallId ? null : boulder.WallId, pickedTime);

            db.Attempts.Add(attempt);
            db.ActivityLog.Add(AttemptActivityEntries.For(attempt, boulder.WallId)); // the entry commits with the attempt
            await db.SaveChangesAsync();

            BlocwerkMetrics.RecordAttemptLogged(boulder.WallId);

            _logger.LogInformation("Attempt logged on boulder {BoulderId} of type {AttemptType} by {UserId}", boulder.Id, type, user.Id);

            if (startsSession && _sessionAutoStart is not null)
            {
                await _sessionAutoStart.OnLoggedAsync(user.Id, boulder.WallId, attempt.Timestamp);
            }

            // Notify the boulder's setters + creator ONLY for this person's first send or flash of it — never a
            // plain attempt, and only here, past the draft/replay/debounce early-returns, so a replayed
            // or debounced call never re-notifies. Flash vs send is taken from the AttemptType. Not in a gym's section: the
            // notice names the climber, and logs there are nobody else's to read.
            if (_pushNotificationService is not null && db.OpenSectionId != boulder.WallId && type is AttemptType.Send or AttemptType.Flash
                && !await db.Attempts.AnyAsync(a => a.BoulderId == boulderId && a.UserId == user.Id && a.Id != attempt.Id
                    && (a.Type == AttemptType.Send || a.Type == AttemptType.Flash)))
            {
                await _pushNotificationService.NotifyAscentAsync(boulderId, user.Id, type == AttemptType.Flash, attempt.Laps);
            }

            return attempt;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<List<Attempt>> GetAttemptsForBoulderAsync(Guid boulderId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Attempt.GetForBoulder");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // Who ticked what is for the wall's members: through db.Walls, not the bare boulder id. A gym's section has
            // none and is open to everybody signed in, so there each person reads their own logs only.
            var ownOnly = await GymClimberAccess.OpenForBoulderAsync(db, boulderId, user.Id, SectionAccess.Read);
            return await db.Attempts
                .AsNoTracking()
                .Include(a => a.User)
                .Where(a => a.BoulderId == boulderId && (!ownOnly || a.UserId == user.Id) && db.Walls.Any(w => w.Id == a.Boulder.WallId))
                .OrderByDescending(a => a.Timestamp)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<List<Attempt>> GetMyAttemptsAsync(Guid? wallId = null)
    {
        using var op = BlocwerkMetrics.TimeOperation("Attempt.GetMine", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var query = db.Attempts
                .AsNoTracking()
                .Include(a => a.Boulder)
                .Where(a => a.UserId == user.Id);

            if (wallId.HasValue)
            {
                query = query.Where(a => a.Boulder.WallId == wallId.Value);
            }

            return await query.OrderByDescending(a => a.Timestamp).ToListAsync();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task DeleteAttemptAsync(Guid attemptId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Attempt.Delete");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // Own attempts only, on a wall the caller can still see (a kiosk acting as a member: the tablet's wall).
            // In a gym's section always: nobody has to be let in to take back their own.
            var attempt = await db.Attempts.FirstOrDefaultAsync(a => a.Id == attemptId && a.UserId == user.Id);
            if (attempt is null
                || !(await db.Walls.AnyAsync(w => db.Boulders.Any(b => b.Id == attempt.BoulderId && b.WallId == w.Id))
                    || await GymClimberAccess.MayTakeBackAsync(db, attempt.BoulderId)))
            {
                _logger.LogWarning("Cannot delete attempt {AttemptId}: not found for {UserId}", attemptId, user.Id);
                throw new InvalidOperationException("Attempt not found");
            }

            await AttemptActivityEntries.RemoveForAsync(db, attempt.Id); // its "sent this" goes in the same save
            db.Attempts.Remove(attempt);
            await db.SaveChangesAsync();

            // Without a log the person's vote on the grade stops counting, and so may the dispute.
            await GradeDisputeThreads.LapseAsync(db, [attempt.BoulderId]);
            await db.SaveChangesAsync();

            _logger.LogInformation("Attempt {AttemptId} deleted by {UserId}", attemptId, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<bool> HasBeenSentByOthersAsync(Guid boulderId, Guid ownerId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Attempt.HasBeenSentByOthers");
        try
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            return await db.Attempts
                .AsNoTracking()
                .AnyAsync(a => a.BoulderId == boulderId
                    && a.UserId != ownerId
                    && (a.Type == AttemptType.Send || a.Type == AttemptType.Flash));
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<AttemptSummary> GetBoulderSummaryForUserAsync(Guid boulderId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Attempt.GetBoulderSummary");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // Only the attempt Type is needed to compute the summary — pull that single column
            // rather than materialising whole Attempt rows (notes, timestamps, fks) just to count.
            var types = await db.Attempts
                .AsNoTracking()
                .Where(a => a.BoulderId == boulderId && a.UserId == user.Id)
                .Select(a => a.Type)
                .ToListAsync();

            return new AttemptSummary(
                TotalAttempts: types.Count,
                HasSent: types.Contains(AttemptType.Send),
                HasFlashed: types.Contains(AttemptType.Flash));
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
