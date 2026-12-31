// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Public;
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

    /// <summary>The answer for something that is not in the gym's sections.</summary>
    public const string NotFoundMessage = "It is no longer there, so nobody can be barred for it.";

    /// <summary>The refusal to bar somebody with a role in the gym, or a deleted account. It does not say which: only a few people help run a gym.</summary>
    public const string NotPossibleMessage = "Whoever this is by can't be barred.";

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymBarView>> ListAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, _) = await OpenAsync(gymId, ct);
        await using var held = db;
        var rows = await db.GymBars.IgnoreQueryFilters().AsNoTracking().Where(b => b.GymId == gymId).OrderByDescending(b => b.CreatedAt)
            .ToListAsync(ct);
        var people = rows.Select(b => b.UserId).ToArray();
        var names = await GymSharingConsent.Sharing(db, db.Users.AsNoTracking().Where(u => people.Contains(u.Id)))
            .Select(u => new { u.Id, u.DisplayName, u.CustomDisplayName }).ToDictionaryAsync(u => u.Id, ct);
        return rows.ConvertAll(b => new GymBarView(
            b.Id,
            names.GetValueOrDefault(b.UserId) is { } person ? GuestPeopleQueries.Shown(person.DisplayName, person.CustomDisplayName) : null,
            b.FromKind,
            b.CreatedAt));
    }

    /// <inheritdoc />
    public async Task BarAsync(Guid gymId, ReportTargetKind kind, Guid targetId, CancellationToken ct = default)
    {
        var (db, admin) = await OpenAsync(gymId, ct);
        await using var held = db;
        await BarAsync(db, gymId, admin, await AuthorAsync(db, gymId, kind, targetId, ct), kind, ct);
    }

    /// <inheritdoc />
    public async Task BarByReportAsync(Guid gymId, Guid reportId, CancellationToken ct = default)
    {
        var (db, admin) = await OpenAsync(gymId, ct);
        await using var held = db;
        var about = await GymReportService.Visible(db, gymId, admin).Where(r => r.Id == reportId)
            .Select(r => new { r.TargetUserId, r.TargetKind }).FirstOrDefaultAsync(ct);
        await BarAsync(db, gymId, admin, about?.TargetUserId, about?.TargetKind ?? default, ct);
    }

    private async Task BarAsync(BlocwerkDbContext db, Guid gymId, Guid admin, Guid? author, ReportTargetKind kind, CancellationToken ct)
    {
        var userId = author ?? throw new UserFacingException(NotFoundMessage);

        // Beside a change of who runs the gym: nobody who just got a role is barred, and nobody bars who just lost theirs.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeLiveAsync(db, gymId, ct);
        await EnsureAdminAsync(db, gymId, admin, ct);
        if (GhostUser.Is(userId) || !await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == userId && u.DeletedAt == null, ct)
            || await db.GymMembers.IgnoreQueryFilters().AnyAsync(m => m.GymId == gymId && m.UserId == userId, ct))
        {
            throw new UserFacingException(NotPossibleMessage);
        }

        if (await db.GymBars.IgnoreQueryFilters().AnyAsync(b => b.GymId == gymId && b.UserId == userId, ct))
        {
            return;
        }

        db.GymBars.Add(new GymBar { GymId = gymId, UserId = userId, BarredById = admin, FromKind = kind });
        db.GymLog.Add(new GymLogEntry { GymId = gymId, ActorId = admin, SubjectUserId = userId, Type = GymLogType.Barred });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("User {UserId} barred from gym {GymId} by {AdminId}", userId, gymId, admin);
    }

    /// <inheritdoc />
    public async Task LiftAsync(Guid gymId, Guid barId, CancellationToken ct = default)
    {
        var (db, admin) = await OpenAsync(gymId, ct);
        await using var held = db;
        if (await db.GymBars.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.GymId == gymId && b.Id == barId, ct) is not { } bar)
        {
            return;
        }

        db.GymBars.Remove(bar);
        db.GymLog.Add(new GymLogEntry { GymId = gymId, ActorId = admin, SubjectUserId = bar.UserId, Type = GymLogType.BarLifted });
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Bar of user {UserId} from gym {GymId} lifted by {AdminId}", bar.UserId, gymId, admin);
    }

    // What others can see there and object to. Who only logs, rates or votes is shown to nobody, so nobody can point at them.
    private static Task<Guid?> AuthorAsync(BlocwerkDbContext db, Guid gymId, ReportTargetKind kind, Guid targetId, CancellationToken ct)
    {
        var boulders = db.Boulders.IgnoreQueryFilters().Where(b => b.Wall.GymId == gymId && b.Wall.Kind == WallKind.Section);
        var author = kind switch
        {
            ReportTargetKind.Comment => db.BoulderComments.IgnoreQueryFilters()
                .Where(c => c.Id == targetId && boulders.Any(b => b.Id == c.BoulderId)).Select(c => (Guid?)c.UserId),
            ReportTargetKind.DisputeMessage => db.GradeDiscussionMessages.IgnoreQueryFilters()
                .Where(m => m.Id == targetId && boulders.Any(b => b.Id == m.Discussion.BoulderId)).Select(m => (Guid?)m.UserId),
            ReportTargetKind.BetaVideo => db.BetaVideos.IgnoreQueryFilters()
                .Where(v => v.Id == targetId && boulders.Any(b => b.Id == v.BoulderId)).Select(v => (Guid?)v.UploadedByUserId),
            ReportTargetKind.Boulder => boulders.Where(b => b.Id == targetId).Select(b => (Guid?)b.CreatedByUserId),
            _ => null,
        };
        return author?.FirstOrDefaultAsync(ct) ?? Task.FromResult<Guid?>(null);
    }

    private async Task<(BlocwerkDbContext Db, Guid AdminId)> OpenAsync(Guid gymId, CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Barring people from a gym");
        var user = await currentUser.GetCurrentUserAsync();
        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        try
        {
            await EnsureAdminAsync(db, gymId, user.Id, ct);
            return (db, user.Id);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    private static async Task EnsureAdminAsync(BlocwerkDbContext db, Guid gymId, Guid userId, CancellationToken ct)
    {
        if (!await db.GymMembers.IgnoreQueryFilters().AnyAsync(
            m => m.GymId == gymId && m.UserId == userId && m.Role == GymRole.Admin && m.User.DeletedAt == null && m.User.SuspendedAt == null, ct))
        {
            throw new UnauthorizedAccessException(NotAllowed);
        }
    }
}
