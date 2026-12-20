// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Linq.Expressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <inheritdoc cref="IGymAscentService"/>
public sealed class GymAscentService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ILogger<GymAscentService> logger,
    IKioskContext? kiosk = null) : IGymAscentService
{
    /// <summary>The refusal of a grade that is on neither scale.</summary>
    public const string GradeMessage = "grade must be a Font or V grade, e.g. 6B or V5.";

    /// <summary>The refusal of a time later than <see cref="FutureSlack"/> from now.</summary>
    public const string FutureMessage = "loggedAt must not be in the future.";

    /// <summary>How far ahead of the server's clock a climb's time may be: a phone's clock is never exact.</summary>
    public static readonly TimeSpan FutureSlack = TimeSpan.FromMinutes(5);

    /// <summary>The refusal of a replay key the caller already used for a climb in another gym.</summary>
    public const string ReusedRequestIdMessage = "This clientRequestId was already used for a climb in another gym.";

    /// <summary>The refusal of a session that is not the caller's, has not ended or is in another place than the climb.</summary>
    public const string SessionMessage = "Session not found.";

    /// <summary>The refusal of a time outside the ended session the climb is logged for.</summary>
    public const string OutsideSessionMessage = "loggedAt must be inside the session.";

    /// <inheritdoc />
    public async Task<GymAscent> LogAsync(
        Guid? gymId, string? grade, AttemptType type, DateTimeOffset? loggedAt = null, Guid? clientRequestId = null, Guid? sessionId = null, CancellationToken ct = default)
    {
        ClientRequestIds.EnsureValid(clientRequestId);
        var font = grade?.Trim() is { } given && GradeScale.IsFont(given) is { } isFont ? (isFont ? given : GradeScale.ToFont(given)) : null;
        if (font is null)
        {
            throw new UserFacingException(GradeMessage);
        }

        if (loggedAt > DateTimeOffset.UtcNow + FutureSlack)
        {
            throw new UserFacingException(FutureMessage);
        }

        var (db, userId) = await OpenAsync(ct);
        await using var held = db;
        KioskGuard.EnsureNotKiosk(kiosk, "Logging a climb by grade");

        // First, so a retry answers its climb also once the gym was hidden.
        if (await ReplayedAsync(db, userId, gymId, clientRequestId, ct) is { } replayed)
        {
            return replayed;
        }

        // A hidden gym takes no climbs, from its maintainers either; what was logged before stays readable.
        if (gymId is { } inGym && !await db.Gyms.AnyAsync(g => g.Id == inGym && !g.IsHidden, ct))
        {
            throw new InvalidOperationException(GymService.NotFoundMessage);
        }

        var ascent = new GymAscent
        {
            UserId = userId, GymId = gymId, WithoutGym = gymId is null, Grade = font, Type = type, ClientRequestId = clientRequestId,
            LoggedAt = (loggedAt ?? DateTimeOffset.UtcNow).ToUniversalTime(),
        };
        await PlaceInTimeAsync(db, ascent, sessionId, loggedAt is not null, ct);
        db.GymAscents.Add(ascent);
        return await SaveAsync(db, ascent, ct);
    }

    // The climb's activity, made or extended in this save. Without a session it is grouped like an attempt. For an ended
    // session of the caller in the same place the climb is one of that session: at its start unless a time inside it
    // was sent, and in its activity.
    private static async Task PlaceInTimeAsync(BlocwerkDbContext db, GymAscent ascent, Guid? sessionId, bool timeSent, CancellationToken ct)
    {
        if (sessionId is not { } id)
        {
            ascent.ActivityId = await ActivityGrouping.ResolveActivityIdAsync(db, ascent.UserId, ascent.LoggedAt, null);
            return;
        }

        var session = await db.ClimbingSessions.Include(s => s.Activity).FirstOrDefaultAsync(
            s => s.Id == id && s.UserId == ascent.UserId && s.EndedAt != null && s.WallId == null && s.GymId == ascent.GymId, ct)
            ?? throw new InvalidOperationException(SessionMessage);
        if (!timeSent)
        {
            ascent.LoggedAt = session.StartedAt;
        }
        else if (ascent.LoggedAt < session.StartedAt || ascent.LoggedAt > session.EndedAt)
        {
            throw new UserFacingException(OutsideSessionMessage);
        }

        if (session.Activity is not { } activity)
        {
            ascent.ActivityId = await ActivityGrouping.ResolveActivityIdAsync(db, ascent.UserId, ascent.LoggedAt, null);
            return;
        }

        // As grouping does for an item at the edge of its activity.
        activity.StartedAt = ascent.LoggedAt < activity.StartedAt ? ascent.LoggedAt : activity.StartedAt;
        activity.LastEventAt = ascent.LoggedAt > activity.LastEventAt ? ascent.LoggedAt : activity.LastEventAt;
        ascent.ActivityId = activity.Id;
    }

    private async Task<GymAscent> SaveAsync(BlocwerkDbContext db, GymAscent ascent, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (ascent.ClientRequestId is not null)
        {
            // Two sends of one request at once: the unique key let the other one in, and this one answers its climb.
            await using var again = await contexts.CreateDbContextAsync(ct);
            if (await ReplayedAsync(again, ascent.UserId, ascent.GymId, ascent.ClientRequestId, ct) is not { } first)
            {
                throw;
            }

            return first;
        }

        logger.LogInformation("Climb {AscentId} logged by grade in gym {GymId} by {UserId}", ascent.Id, ascent.GymId, ascent.UserId);
        return ascent;
    }

    // The caller's own earlier send of this request only: a key is unique per user, not across users. A climb whose gym
    // was deleted since is in no gym, and is not one logged without a gym either.
    private static async Task<GymAscent?> ReplayedAsync(BlocwerkDbContext db, Guid userId, Guid? gymId, Guid? clientRequestId, CancellationToken ct)
    {
        if (clientRequestId is not { } key || await db.GymAscents.FirstOrDefaultAsync(a => a.UserId == userId && a.ClientRequestId == key, ct) is not { } replayed)
        {
            return null;
        }

        return replayed.GymId == gymId && replayed.WithoutGym == (gymId is null)
            ? replayed
            : throw new ArgumentOutOfRangeException(nameof(clientRequestId), ReusedRequestIdMessage);
    }

    /// <inheritdoc />
    public Task<GymAscentPage> ListMineAsync(Guid? gymId, int page, int limit, CancellationToken ct = default) =>
        ListAsync(a => gymId == null || a.GymId == gymId, page, limit, ct);

    /// <inheritdoc />
    public Task<GymAscentPage> ListWithoutGymAsync(int page, int limit, CancellationToken ct = default) =>
        ListAsync(a => a.WithoutGym, page, limit, ct);

    /// <inheritdoc />
    public Task<bool> DeleteMineAsync(Guid? gymId, Guid ascentId, CancellationToken ct = default) =>
        DeleteAsync(a => gymId == null || a.GymId == gymId, ascentId, ct);

    /// <inheritdoc />
    public Task<bool> DeleteWithoutGymAsync(Guid ascentId, CancellationToken ct = default) =>
        DeleteAsync(a => a.WithoutGym, ascentId, ct);

    private async Task<GymAscentPage> ListAsync(Expression<Func<GymAscent, bool>> place, int page, int limit, CancellationToken ct)
    {
        page = Math.Clamp(page, 0, GymService.MaxPage);
        limit = Math.Clamp(limit, 1, GymService.MaxPageSize);
        var (db, userId) = await OpenAsync(ct);
        await using var held = db;

        // One more than the page, to know whether another follows.
        var rows = await db.GymAscents.AsNoTracking()
            .Where(a => a.UserId == userId).Where(place)
            .OrderByDescending(a => a.LoggedAt).ThenBy(a => a.Id)
            .Skip(page * limit).Take(limit + 1)
            .ToListAsync(ct);
        return new GymAscentPage(rows.Take(limit).ToList(), rows.Count > limit && page < GymService.MaxPage ? page + 1 : null);
    }

    private async Task<bool> DeleteAsync(Expression<Func<GymAscent, bool>> place, Guid ascentId, CancellationToken ct)
    {
        var (db, userId) = await OpenAsync(ct);
        await using var held = db;
        KioskGuard.EnsureNotKiosk(kiosk, "Deleting a climb logged by grade");
        if (await db.GymAscents.Where(a => a.Id == ascentId && a.UserId == userId).Where(place).FirstOrDefaultAsync(ct) is not { } ascent)
        {
            return false;
        }

        db.GymAscents.Remove(ascent);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Climb {AscentId} logged by grade deleted by {UserId}", ascentId, userId);
        return true;
    }

    // The caller and a context of theirs. Signed out, suspended or deleted: refused before anything is read.
    private async Task<(BlocwerkDbContext Db, Guid UserId)> OpenAsync(CancellationToken ct)
    {
        var user = await currentUser.GetCurrentUserAsync();
        if (user.IsSuspended || user.DeletedAt is not null)
        {
            throw new UnauthorizedAccessException("This account can't use gyms.");
        }

        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        return (db, user.Id);
    }
}
