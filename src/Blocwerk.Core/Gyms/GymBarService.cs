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

/// <inheritdoc />
public sealed partial class GymBarService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IBetaVideoStorage videoStorage,
    ILogger<GymBarService> logger,
    IKioskContext? kiosk = null) : IGymBarService
{
    /// <summary>The refusal for anybody who is no admin of the gym, and for a gym that is not there.</summary>
    public const string NotAllowed = "Only the gym's admins can do this.";

    /// <summary>The answer for somebody who wrote nothing in the gym's sections, or an account that does not exist.</summary>
    public const string NotFoundMessage = "Person not found";

    /// <summary>The refusal to bar somebody with a role in the gym.</summary>
    public const string MaintainerMessage = "This person helps run the gym. Take away their role first.";

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymBarView>> ListAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, _) = await OpenAsync(gymId, ct);
        await using var held = db;
        var rows = await db.GymBars.IgnoreQueryFilters().AsNoTracking().Where(b => b.GymId == gymId).OrderByDescending(b => b.CreatedAt)
            .Select(b => new { b.UserId, b.User.DisplayName, b.User.CustomDisplayName, b.CreatedAt }).ToListAsync(ct);
        return rows.ConvertAll(b => new GymBarView(
            b.UserId,
            db.IsListedAsHidden(b.UserId)
                ? PlaceholderIdentity.DisplayName
                : string.IsNullOrWhiteSpace(b.CustomDisplayName) ? b.DisplayName : b.CustomDisplayName,
            b.CreatedAt));
    }

    /// <inheritdoc />
    public async Task BarAsync(Guid gymId, Guid userId, CancellationToken ct = default)
    {
        var (db, admin) = await OpenAsync(gymId, ct);
        await using var held = db;
        if (await db.GymMembers.IgnoreQueryFilters().AnyAsync(m => m.GymId == gymId && m.UserId == userId, ct))
        {
            throw new UserFacingException(MaintainerMessage);
        }

        if (GhostUser.Is(userId) || !await WroteThereAsync(db, gymId, userId, ct))
        {
            throw new InvalidOperationException(NotFoundMessage);
        }

        if (await db.GymBars.IgnoreQueryFilters().AnyAsync(b => b.GymId == gymId && b.UserId == userId, ct))
        {
            return;
        }

        db.GymBars.Add(new GymBar { GymId = gymId, UserId = userId, BarredById = admin });
        db.GymLog.Add(new GymLogEntry { GymId = gymId, ActorId = admin, SubjectUserId = userId, Type = GymLogType.Barred });
        await db.SaveChangesAsync(ct);
        logger.LogInformation("User {UserId} barred from gym {GymId} by {AdminId}", userId, gymId, admin);
    }

    /// <inheritdoc />
    public async Task LiftAsync(Guid gymId, Guid userId, CancellationToken ct = default)
    {
        var (db, admin) = await OpenAsync(gymId, ct);
        await using var held = db;
        if (await db.GymBars.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.GymId == gymId && b.UserId == userId, ct) is not { } bar)
        {
            return;
        }

        db.GymBars.Remove(bar);
        db.GymLog.Add(new GymLogEntry { GymId = gymId, ActorId = admin, SubjectUserId = userId, Type = GymLogType.BarLifted });
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Bar of user {UserId} from gym {GymId} lifted by {AdminId}", userId, gymId, admin);
    }

    // Everything they can leave there, logs and votes too: whoever could add it can be kept from adding more.
    private static Task<bool> WroteThereAsync(BlocwerkDbContext db, Guid gymId, Guid userId, CancellationToken ct) =>
        db.Boulders.IgnoreQueryFilters().AnyAsync(
            b => b.Wall.GymId == gymId && b.Wall.Kind == WallKind.Section
                && (b.CreatedByUserId == userId || b.Comments.Any(c => c.UserId == userId)
                    || b.Ratings.Any(r => r.UserId == userId) || b.BetaVideos.Any(v => v.UploadedByUserId == userId)
                    || b.Attempts.Any(a => a.UserId == userId) || db.GradeVotes.Any(v => v.BoulderId == b.Id && v.UserId == userId)),
            ct);

    private async Task<(BlocwerkDbContext Db, Guid AdminId)> OpenAsync(Guid gymId, CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Barring people from a gym");
        var user = await currentUser.GetCurrentUserAsync();
        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        if (await db.GymMembers.IgnoreQueryFilters().AnyAsync(
            m => m.GymId == gymId && m.UserId == user.Id && m.Role == GymRole.Admin && m.User.DeletedAt == null && m.User.SuspendedAt == null, ct))
        {
            return (db, user.Id);
        }

        await db.DisposeAsync();
        throw new UnauthorizedAccessException(NotAllowed);
    }
}
