using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services.Health;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// Merges a source user into a target user (see <see cref="IAccountMergeService"/>). The whole merge
/// runs in one transaction on a single <see cref="BlocwerkDbContext"/> and commits exactly once, so a
/// failure at any step leaves the two accounts untouched.
/// </summary>
public partial class AccountMergeService : IAccountMergeService
{
    private readonly IDbContextFactory<BlocwerkDbContext> dbContextFactory;
    private readonly ILogger<AccountMergeService> logger;
    private readonly IAccountSessionStates? sessions;

    public AccountMergeService(
        IDbContextFactory<BlocwerkDbContext> dbContextFactory,
        ILogger<AccountMergeService> logger,
        IAccountSessionStates? sessions = null)
    {
        this.dbContextFactory = dbContextFactory;
        this.logger = logger;
        this.sessions = sessions;
    }

    public async Task MergeUsersAsync(Guid sourceUserId, Guid targetUserId)
    {
        if (sourceUserId == targetUserId)
        {
            throw new InvalidOperationException("Cannot merge a user into itself.");
        }

        // The Ghost system row is not an account and must never take part in a merge, in either
        // direction. As the TARGET it would pull a real person's whole history onto a row nobody can
        // sign in as; as the SOURCE it would re-point every anonymously-set boulder in the
        // installation onto somebody's account and then delete the seeded row the FK depends on.
        // The same refusal the deletion service already makes, made here too.
        if (GhostUser.Is(sourceUserId) || GhostUser.Is(targetUserId))
        {
            throw new InvalidOperationException("The Ghost system user cannot be merged.");
        }

        await using var db = await dbContextFactory.CreateDbContextAsync();
        db.GuestWritesAllowed = true;
        db.ShowHiddenAccounts = true;

        // CurrentUserId stays Guid.Empty on this fresh context, which disables the Wall membership
        // query filter (it short-circuits to "true"). Wall updates below still call IgnoreQueryFilters
        // defensively so the merge can never be silently scoped away.
        var source = await db.Users.FirstOrDefaultAsync(u => u.Id == sourceUserId)
                     ?? throw new InvalidOperationException($"Source user {sourceUserId} does not exist.");
        var target = await db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId)
                     ?? throw new InvalidOperationException($"Target user {targetUserId} does not exist.");

        // Refresh tokens are keyed by the provider subject (nameid), not by User.Id, so capture the
        // source's provider subjects up front — before its identities are re-pointed at the target —
        // to know which tokens to drop.
        var sourceProviderSubjects = await db.UserIdentities
            .Where(i => i.UserId == sourceUserId)
            .Select(i => i.ProviderUserId)
            .ToListAsync();

        // The merge writes across walls, mostly in bulk: its saves (the membership, rating and favourite
        // dedup, the source's removal) write no wall rows, and every wall of the source's footprint gets
        // one resync in the transaction instead (FeedAccountRows).
        using var feedScope = FeedScope.BeginAccount("account-merge");
        await using var transaction = await db.Database.BeginTransactionAsync();
        await LockUsersAsync(db, sourceUserId, targetUserId);
        await EnsureNeitherIsSuspendedAsync(db, sourceUserId, targetUserId);
        await EnsureSourceHasNothingToShowAsync(db, sourceUserId);
        var feedWalls = await FeedAccountRows.WallsAsync(db, sourceUserId, logger);

        await RepointSimpleForeignKeysAsync(db, sourceUserId, targetUserId);
        await RepointRestrictForeignKeysAsync(db, sourceUserId, targetUserId);

        await MoveWallTrainingAsync(db, sourceUserId, targetUserId);
        await DedupWallMembersAsync(db, sourceUserId, targetUserId);
        await DedupBoulderRatingsAsync(db, sourceUserId, targetUserId);
        await MoveGradeVotesAsync(db, sourceUserId, targetUserId);
        await MoveStyleVotesAsync(db, sourceUserId, targetUserId);
        await MoveGymPreferencesAsync(db, sourceUserId, targetUserId);
        await DedupBoulderFavoritesAsync(db, sourceUserId, targetUserId);
        await DedupBoulderProjectsAsync(db, sourceUserId, targetUserId);
        await MergeBlocksAsync(db, sourceUserId, targetUserId);
        await MoveImportedClimbsAsync(db, sourceUserId, targetUserId);
        await DedupBoulderSettersAsync(db, sourceUserId, targetUserId);
        await MoveReportsAsync(db, sourceUserId, targetUserId);
        await MoveOwnedToolsAsync(db, sourceUserId, targetUserId);
        await MoveWallUpdatesAsync(db, sourceUserId, targetUserId);
        await MoveDevicesAsync(db, sourceUserId, targetUserId);

        // Move the source's provider identities onto the target so every provider that used to resolve
        // to the source now resolves to the target.
        await db.UserIdentities
            .Where(i => i.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.UserId, targetUserId));

        await MoveAppleLinkAsync(db, sourceUserId, targetUserId);

        // RefreshToken.UserId is the JWT subject string, not a User FK — just drop the source's.
        if (sourceProviderSubjects.Count > 0)
        {
            await db.RefreshTokens
                .Where(t => sourceProviderSubjects.Contains(t.UserId))
                .ExecuteDeleteAsync();
        }

        // Keep the target's profile, but never lose an Admin role in the merge.
        if (source.Role > target.Role)
        {
            target.Role = source.Role;
            await db.SaveChangesAsync();
        }

        // The source's comments and climbs were readable under its real name once; they are the target's now.
        if (source.SharedInfoBefore && !target.SharedInfoBefore)
        {
            target.SharedInfoBefore = true;
            await db.SaveChangesAsync();
        }

        // The same in gyms. Whether they share there stays the target's own answer, unless one of them picked "nothing".
        target.SharedInfoInGymsBefore |= source.SharedInfoInGymsBefore;

        // Neither account's comments become readable by the join: the later first look counts, and none if one never had it.
        // The notice comes again for whatever either of them was not told.
        target.PublicWallNoticeFirstSeenAt = Both(source.PublicWallNoticeFirstSeenAt, target.PublicWallNoticeFirstSeenAt, later: true);
        target.PublicWallNoticeSeenAt = Both(source.PublicWallNoticeSeenAt, target.PublicWallNoticeSeenAt, later: false);
        target.TimeZoneId ??= source.TimeZoneId;
        await db.SaveChangesAsync();

        await KeepLaterSessionEndAsync(db, sourceUserId, targetUserId);
        await KeepHiddenAsync(db, sourceUserId, targetUserId);
        db.Users.Remove(source);
        await db.SaveChangesAsync();
        await FeedAccountRows.MergeAsync(db, sourceUserId, targetUserId, feedWalls, logger);

        await transaction.CommitAsync();
        sessions?.Forget(sourceUserId);
        sessions?.Forget(targetUserId);

        logger.LogInformation(
            "Merged user {SourceUserId} into {TargetUserId} (final role {Role}).",
            sourceUserId,
            targetUserId,
            target.Role);
    }

    private static DateTimeOffset? Both(DateTimeOffset? one, DateTimeOffset? other, bool later) =>
        one is null || other is null ? null : (one > other) == later ? one : other;

    /// <summary>
    /// Signed out everywhere on either account holds for the surviving one: the later moment wins, or a session of the
    /// account that is joined would come back to life. Read after the rows are locked, not from the loaded entities.
    /// </summary>
    private static async Task KeepLaterSessionEndAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var ended = await db.Users.Where(u => u.Id == sourceUserId || u.Id == targetUserId).Select(u => u.SessionsEndedAt).ToListAsync();
        if (ended.Max() is { } later)
        {
            await db.Users.Where(u => u.Id == targetUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.SessionsEndedAt, later));
        }
    }

    /// <summary>
    /// Takes both user rows until the merge commits, lower id first so two merges cannot deadlock. A phone's Health write
    /// takes its user's row first too (see <see cref="HealthTimeService"/>), so none runs beside the merge: one for the
    /// source waits and then finds nothing of the source, and the target's opt-in cannot change halfway through.
    /// </summary>
    private static async Task LockUsersAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        foreach (var id in new[] { sourceUserId, targetUserId }.Order())
        {
            await db.Users.Where(u => u.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.HealthSyncSince, u => u.HealthSyncSince));
        }
    }

    /// <summary>
    /// Re-points the FKs that can be blindly updated (Cascade / nullable / no-FK staging columns): the
    /// source's rows simply become the target's.
    /// </summary>
    private static async Task RepointSimpleForeignKeysAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        await db.Attempts.Where(x => x.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UserId, targetUserId));
        // Health data follows only into an account that opted in itself.
        if (!await db.Users.AnyAsync(u => u.Id == targetUserId && u.HealthSyncSince != null))
        {
            await HealthDataRemoval.RemoveAllAsync(db, sourceUserId);
        }
        else
        {
            await HealthDataRemoval.RemoveOverlapsAsync(db, sourceUserId, targetUserId);
        }

        await db.Activities.Where(x => x.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UserId, targetUserId));
        await db.ActivityLog.Where(x => x.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UserId, targetUserId));
        await db.ActivityLog.Where(x => x.SubjectUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.SubjectUserId, targetUserId));
        await db.BoulderComments.Where(x => x.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UserId, targetUserId));
        await db.GradeDiscussionMessages.Where(x => x.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UserId, targetUserId));
        await db.HangboardSessions.Where(x => x.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UserId, targetUserId));
        await db.PullupSessions.Where(x => x.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UserId, targetUserId));
        // One past session open for logging per person: the kept account's stays open, the other's is finished.
        if (await db.ClimbingSessions.AnyAsync(x => x.UserId == targetUserId && x.LoggingOpenedAt != null))
        {
            await db.ClimbingSessions.Where(x => x.UserId == sourceUserId && x.LoggingOpenedAt != null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LoggingOpenedAt, (DateTimeOffset?)null));
        }

        await db.ClimbingSessions.Where(x => x.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UserId, targetUserId));
        await db.GymAscents.Where(x => x.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UserId, targetUserId));
        await db.ApiKeys.Where(x => x.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UserId, targetUserId));

        // Nullable creator column.
        await db.HoldLinks.Where(x => x.CreatedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.CreatedByUserId, (Guid?)targetUserId));

        // Nullable staging columns (no FK constraint, but still user-referencing).
        await db.Walls.IgnoreQueryFilters().Where(x => x.StagedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.StagedByUserId, (Guid?)targetUserId));
        await db.WallPanels.Where(x => x.StagedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.StagedByUserId, (Guid?)targetUserId));
    }

    /// <summary>
    /// The source's training projects follow to the target. The Wall Training switch does not: only an administrator
    /// turns it on, so the source's row goes with the source. The target reads the notice on their own.
    /// </summary>
    private static async Task MoveWallTrainingAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        // Both accounts are the same person, and the walls moved with them: what they agreed to still stands.
        // First: a photo of a wall being stored now holds its row, so this waits for it and the next line moves it too.
        await db.WallTrainingConsents.IgnoreQueryFilters().Where(c => c.GivenByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.GivenByUserId, targetUserId));
        await db.TrainingProjects.Where(p => p.OwnerUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.OwnerUserId, targetUserId));
        await db.TrainingAccesses.Where(a => a.UserId == sourceUserId).ExecuteDeleteAsync();
        await db.TrainingNoticeReads.Where(n => n.UserId == sourceUserId).ExecuteDeleteAsync();
    }

    /// <summary>
    /// Moves the source's Apple ID onto the target when the target has none, so it keeps signing in to the surviving
    /// account; when the target has its own, the target's stays and the source's goes with the source row.
    /// </summary>
    private static async Task MoveAppleLinkAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        if (await db.AppleLinks.AnyAsync(l => l.UserId == targetUserId))
        {
            await db.AppleLinks.Where(l => l.UserId == sourceUserId).ExecuteDeleteAsync();
            return;
        }

        await db.AppleLinks.Where(l => l.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.UserId, targetUserId));
    }

    /// <summary>
    /// Re-points the Restrict FKs. These would block the final source delete if left dangling, so they
    /// must move to the target before the user row is removed.
    /// </summary>
    private static async Task RepointRestrictForeignKeysAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        // A public wall stays public through a merge, on purpose: both accounts are the same person, who made it public.
        // (An account deletion hands the wall to somebody else, and makes it private: AccountDeletionService.Ownership.)
        await db.Walls.IgnoreQueryFilters().Where(x => x.OwnerId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.OwnerId, targetUserId));
        await db.Boulders.Where(x => x.CreatedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.CreatedByUserId, targetUserId));
        await db.GradeProposals.Where(x => x.ProposedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ProposedByUserId, targetUserId));
        await db.BetaVideos.Where(x => x.UploadedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UploadedByUserId, targetUserId));
        await db.WallResets.Where(x => x.ResetByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ResetByUserId, targetUserId));
        await db.WallRemovedPhotos.IgnoreQueryFilters().Where(x => x.RemovedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RemovedByUserId, targetUserId));
    }
}
