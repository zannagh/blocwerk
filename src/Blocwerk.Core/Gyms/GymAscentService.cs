// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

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

    /// <inheritdoc />
    public async Task<GymAscent> LogAsync(
        Guid gymId, string? grade, AttemptType type, DateTimeOffset? loggedAt = null, Guid? clientRequestId = null, CancellationToken ct = default)
    {
        ClientRequestIds.EnsureValid(clientRequestId);
        var font = grade?.Trim() is { } given && !InBetweenGrades.Is(given) && GradeScale.IsFont(given) is { } isFont
            ? (isFont ? given : GradeScale.ToFont(given))
            : null;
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
        KioskGuard.EnsureNotKiosk(kiosk, "Logging a climb in a gym");

        // First, so a retry answers its climb also once the gym was hidden.
        if (await ReplayedAsync(db, userId, gymId, clientRequestId, ct) is { } replayed)
        {
            return replayed;
        }

        // A hidden gym takes no climbs, from its maintainers either; what was logged before stays readable.
        if (!await db.Gyms.AnyAsync(g => g.Id == gymId && !g.IsHidden, ct))
        {
            throw new InvalidOperationException(GymService.NotFoundMessage);
        }

        var ascent = new GymAscent
        {
            UserId = userId, GymId = gymId, Grade = font, Type = type, ClientRequestId = clientRequestId,
            LoggedAt = loggedAt ?? DateTimeOffset.UtcNow,
        };

        // Grouped like an attempt: the activity is made or extended in this save.
        ascent.ActivityId = await ActivityGrouping.ResolveActivityIdAsync(db, userId, ascent.LoggedAt, null);
        db.GymAscents.Add(ascent);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (clientRequestId is not null)
        {
            // Two sends of one request at once: the unique key let the other one in, and this one answers its climb.
            await using var again = await contexts.CreateDbContextAsync(ct);
            if (await ReplayedAsync(again, userId, gymId, clientRequestId, ct) is not { } first)
            {
                throw;
            }

            return first;
        }

        logger.LogInformation("Climb {AscentId} logged by grade in gym {GymId} by {UserId}", ascent.Id, gymId, userId);
        return ascent;
    }

    // The caller's own earlier send of this request only: a key is unique per user, not across users.
    private static async Task<GymAscent?> ReplayedAsync(BlocwerkDbContext db, Guid userId, Guid gymId, Guid? clientRequestId, CancellationToken ct)
    {
        if (clientRequestId is not { } key || await db.GymAscents.FirstOrDefaultAsync(a => a.UserId == userId && a.ClientRequestId == key, ct) is not { } replayed)
        {
            return null;
        }

        return replayed.GymId == gymId ? replayed : throw new ArgumentOutOfRangeException(nameof(clientRequestId), ReusedRequestIdMessage);
    }

    /// <inheritdoc />
    public async Task<GymAscentPage> ListMineAsync(Guid? gymId, int page, int limit, CancellationToken ct = default)
    {
        page = Math.Clamp(page, 0, GymService.MaxPage);
        limit = Math.Clamp(limit, 1, GymService.MaxPageSize);
        var (db, userId) = await OpenAsync(ct);
        await using var held = db;

        // One more than the page, to know whether another follows.
        var rows = await db.GymAscents.AsNoTracking()
            .Where(a => a.UserId == userId && (gymId == null || a.GymId == gymId))
            .OrderByDescending(a => a.LoggedAt).ThenBy(a => a.Id)
            .Skip(page * limit).Take(limit + 1)
            .ToListAsync(ct);
        return new GymAscentPage(rows.Take(limit).ToList(), rows.Count > limit && page < GymService.MaxPage ? page + 1 : null);
    }

    /// <inheritdoc />
    public async Task<bool> DeleteMineAsync(Guid? gymId, Guid ascentId, CancellationToken ct = default)
    {
        var (db, userId) = await OpenAsync(ct);
        await using var held = db;
        KioskGuard.EnsureNotKiosk(kiosk, "Deleting a climb in a gym");
        if (await db.GymAscents.FirstOrDefaultAsync(a => a.Id == ascentId && a.UserId == userId && (gymId == null || a.GymId == gymId), ct) is not { } ascent)
        {
            return false;
        }

        db.GymAscents.Remove(ascent);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Climb {AscentId} in gym {GymId} deleted by {UserId}", ascentId, gymId, userId);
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
