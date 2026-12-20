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

    /// <summary>The refusal of a replay key the caller already used for a climb in another gym.</summary>
    public const string ReusedRequestIdMessage = "This clientRequestId was already used for a climb in another gym.";

    /// <inheritdoc />
    public async Task<GymAscent> LogAsync(
        Guid gymId, string? grade, AttemptType type, DateTimeOffset? loggedAt = null, Guid? clientRequestId = null, CancellationToken ct = default)
    {
        ClientRequestIds.EnsureValid(clientRequestId);
        var font = grade?.Trim() is { } given && GradeScale.IsFont(given) is { } isFont ? (isFont ? given : GradeScale.ToFont(given)) : null;
        if (font is null)
        {
            throw new UserFacingException(GradeMessage);
        }

        var (db, userId) = await OpenAsync(ct);
        await using var held = db;
        KioskGuard.EnsureNotKiosk(kiosk, "Logging a climb in a gym");

        // A hidden gym takes no climbs, from its maintainers either; what was logged before stays readable.
        if (!await db.Gyms.AnyAsync(g => g.Id == gymId && !g.IsHidden, ct))
        {
            throw new InvalidOperationException(GymService.NotFoundMessage);
        }

        // The caller's own earlier send of this request only: a key is unique per user, not across users.
        if (clientRequestId is { } key && await db.GymAscents.FirstOrDefaultAsync(a => a.UserId == userId && a.ClientRequestId == key, ct) is { } replayed)
        {
            return replayed.GymId == gymId ? replayed : throw new ArgumentOutOfRangeException(nameof(clientRequestId), ReusedRequestIdMessage);
        }

        var ascent = new GymAscent
        {
            UserId = userId, GymId = gymId, Grade = font, Type = type, ClientRequestId = clientRequestId,
            LoggedAt = loggedAt ?? DateTimeOffset.UtcNow,
        };

        // Grouped like an attempt: the activity is made or extended in this save.
        ascent.ActivityId = await ActivityGrouping.ResolveActivityIdAsync(db, userId, ascent.LoggedAt, null);
        db.GymAscents.Add(ascent);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Climb {AscentId} logged by grade in gym {GymId} by {UserId}", ascent.Id, gymId, userId);
        return ascent;
    }

    /// <inheritdoc />
    public async Task<GymAscentPage> ListMineAsync(Guid gymId, int page, int limit, CancellationToken ct = default)
    {
        page = Math.Clamp(page, 0, GymService.MaxPage);
        limit = Math.Clamp(limit, 1, GymService.MaxPageSize);
        var (db, userId) = await OpenAsync(ct);
        await using var held = db;

        // One more than the page, to know whether another follows.
        var rows = await db.GymAscents.AsNoTracking()
            .Where(a => a.UserId == userId && a.GymId == gymId)
            .OrderByDescending(a => a.LoggedAt).ThenBy(a => a.Id)
            .Skip(page * limit).Take(limit + 1)
            .ToListAsync(ct);
        return new GymAscentPage(rows.Take(limit).ToList(), rows.Count > limit && page < GymService.MaxPage ? page + 1 : null);
    }

    /// <inheritdoc />
    public async Task<bool> DeleteMineAsync(Guid gymId, Guid ascentId, CancellationToken ct = default)
    {
        var (db, userId) = await OpenAsync(ct);
        await using var held = db;
        KioskGuard.EnsureNotKiosk(kiosk, "Deleting a climb in a gym");
        if (await db.GymAscents.FirstOrDefaultAsync(a => a.Id == ascentId && a.GymId == gymId && a.UserId == userId, ct) is not { } ascent)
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
