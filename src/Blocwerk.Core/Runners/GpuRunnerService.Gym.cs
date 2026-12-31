// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Runners;

/// <summary>
/// A gym's own runners: made on the gym's page by one of its admins, they serve every wall of the gym, sections included,
/// for as long as their owner is an admin of the gym.
/// </summary>
public sealed partial class GpuRunnerService
{
    private const string GymAdminOnly = "Only an admin of this gym can manage its runners.";

    public async Task<IReadOnlyList<GpuRunnerInfo>> ListForGymAsync(Guid gymId)
    {
        var (db, userId) = await OpenForGymAdminAsync(gymId);
        await using (db)
        {
            var runners = db.GpuRunners.Where(r => r.RevokedAt == null && r.Scope == RunnerScope.Owned
                && db.GpuRunnerGyms.Any(g => g.RunnerId == r.Id && g.GymId == gymId));
            var listed = await ProjectAsync(db, runners, userId, null);
            var serving = await queue.Assignments(db)
                .Where(a => db.Walls.IgnoreQueryFilters().Any(w => w.Id == a.WallId && w.GymId == gymId))
                .Select(a => a.RunnerId).Distinct().ToListAsync();

            var noWall = !await db.Walls.IgnoreQueryFilters().AnyAsync(w => w.GymId == gymId);

            // On the gym's page "serves" is about the gym: false while the owner or the runner is shut out.
            return listed.ConvertAll(r => r with { ServesThisWall = serving.Contains(r.Id), GymHasNoWall = noWall });
        }
    }

    public async Task RemoveFromGymAsync(Guid gymId, Guid runnerId)
    {
        ApiKeySessionGuard.EnsureNotApiKeySession(apiKeySession);
        var (db, userId) = await OpenForGymAdminAsync(gymId);
        await using (db)
        {
            if (await db.GpuRunnerGyms.Where(g => g.GymId == gymId && g.RunnerId == runnerId).ExecuteDeleteAsync() == 0)
            {
                throw new UserFacingException("Runner not found");
            }

            // What it still serves by a wall's own link stays with it.
            var still = await queue.Assignments(db).Where(a => a.RunnerId == runnerId).Select(a => a.WallId).ToListAsync();
            var walls = await db.Walls.IgnoreQueryFilters().Where(w => w.GymId == gymId && !still.Contains(w.Id))
                .Select(w => w.Id).ToListAsync();
            await queue.ReleaseRunnerFromWallsAsync(runnerId, walls, CancellationToken.None);
            await recognition.ReleaseRunnerFromWallsAsync(runnerId, walls, CancellationToken.None);
            logger.LogInformation("3D runner {RunnerId} taken off gym {GymId} by {UserId}", runnerId, gymId, userId);
        }
    }

    public async Task<GpuRunnerCreated> CreateForGymAsync(Guid gymId, string name)
    {
        if (!Enabled)
        {
            throw new UserFacingException("3D runners are turned off on this server.");
        }

        ApiKeySessionGuard.EnsureNotApiKeySession(apiKeySession);
        var (db, userId) = await OpenForGymAdminAsync(gymId);
        await using (db)
        {
            await using var held = await LimitLock.HoldPersonAsync(db, userId);
            var (runner, token) = await NewRunnerAsync(db, userId, name);
            db.GpuRunnerGyms.Add(new GpuRunnerGym { RunnerId = runner.Id, GymId = gymId });
            await db.SaveChangesAsync();
            await held.CommitAsync();
            logger.LogInformation(
                "3D runner {RunnerId} ({Name}, key {Prefix}…) created by {UserId} for gym {GymId}", runner.Id, runner.Name, runner.KeyPrefix, userId, gymId);
            var info = (await ProjectAsync(db, db.GpuRunners.Where(r => r.Id == runner.Id), userId, null)).Single();
            return new GpuRunnerCreated(info, token);
        }
    }

    /// <summary>A new, not yet saved runner of the user and its key, within the number one person may have.</summary>
    private async Task<(GpuRunner Runner, string Token)> NewRunnerAsync(BlocwerkDbContext db, Guid userId, string name)
    {
        var max = queue.Options.MaxRunnersPerUser;
        if (await db.GpuRunners.CountAsync(r => r.OwnerUserId == userId && r.RevokedAt == null) >= max)
        {
            throw new UserFacingException($"You already have {max} 3D runners; revoke one before creating another.");
        }

        var (token, prefix) = GpuRunnerTokens.Create();
        var runner = new GpuRunner
        {
            Name = GpuJobQueue.Clip(name, 100) ?? "3D runner", OwnerUserId = userId, KeyHash = GpuRunnerTokens.Hash(token), KeyPrefix = prefix,
        };
        db.GpuRunners.Add(runner);
        return (runner, token);
    }

    private async Task<(BlocwerkDbContext Db, Guid UserId)> OpenForGymAdminAsync(Guid gymId)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        var db = await dbContextFactory.CreateDbContextAsync();
        try
        {
            db.CurrentUserId = user.Id;
            KioskGuard.EnsureNotKiosk(kioskContext, db, AdminAction);
            if (!await db.GymMembers.AnyAsync(m => m.GymId == gymId && m.UserId == user.Id && m.Role == GymRole.Admin))
            {
                throw new UnauthorizedAccessException(GymAdminOnly);
            }

            return (db, user.Id);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
