// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <inheritdoc />
public sealed class UserSuspensionService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ILogger<UserSuspensionService> logger,
    GpuJobQueue queue,
    RecognitionQueue recognition,
    IAccountSessionStates? sessions = null) : IUserSuspensionService
{
    /// <summary>The refusal of suspending one's own account.</summary>
    public const string SelfMessage = "You can't suspend your own account.";

    /// <summary>The refusal of suspending another administrator.</summary>
    public const string AdminMessage = "Administrators can't be suspended. Remove the admin role first.";

    /// <inheritdoc />
    public async Task SuspendAsync(Guid userId, CancellationToken ct = default)
    {
        var (db, actor, target) = await OpenAsync(userId, ct);
        await using (db)
        {
            if (target.Id == actor)
            {
                throw new UserFacingException(SelfMessage);
            }

            if (target.Role == IdentityRole.Admin)
            {
                throw new UserFacingException(AdminMessage);
            }

            if (target.SuspendedAt is null)
            {
                target.SuspendedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);

                // Their votes stop counting; a grade nobody disputes any more has no discussion.
                await GradeDisputeThreads.LapseAsync(db, await db.GradeVotes.IgnoreQueryFilters().Where(v => v.UserId == userId).Select(v => v.BoulderId).Distinct().ToListAsync(ct), ct);
                await db.SaveChangesAsync(ct);
                sessions?.Forget(target.Id);
                logger.LogWarning("User {UserId} suspended by {AdminId}", target.Id, actor);
            }
        }

        // Their runners stopped counting as active, so jobs they had claimed would wait out the lease: requeue them now.
        await queue.ReleaseOwnerRunnersAsync(userId, ct);
        await recognition.ReleaseOwnerRunnersAsync(userId, ct);
    }

    /// <inheritdoc />
    public async Task UnsuspendAsync(Guid userId, CancellationToken ct = default)
    {
        var (db, actor, target) = await OpenAsync(userId, ct);
        await using (db)
        {
            if (target.SuspendedAt is not null)
            {
                target.SuspendedAt = null;
                await db.SaveChangesAsync(ct);
                sessions?.Forget(target.Id);
                logger.LogWarning("User {UserId} unsuspended by {AdminId}", target.Id, actor);
            }
        }
    }

    private async Task<(BlocwerkDbContext Db, Guid Actor, User Target)> OpenAsync(Guid userId, CancellationToken ct)
    {
        var user = await currentUser.GetCurrentUserAsync();
        var db = await contexts.CreateDbContextAsync(ct);
        try
        {
            if (db.KioskWallId is not null)
            {
                throw new KioskRestrictedException("Suspending accounts is not available from a kiosk tablet.");
            }

            await AppAdminGuard.EnsureAppAdminAsync(db, user.Id, ct);
            var target = await db.Users.IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id == userId && u.DeletedAt == null, ct);
            if (target is null || GhostUser.Is(target.Id))
            {
                throw new InvalidOperationException("User not found");
            }

            return (db, user.Id, target);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
