// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Demo;

/// <summary>
/// Makes a demo wall from a source wall, or refreshes one in place: an anonymised copy anybody can read through its
/// share token. Only what <see cref="DemoWallCopyPlan"/> lists as copied goes over (<see cref="DemoWallContent"/>): the
/// wall's settings, its live panels, holds and links, its published boulders and their ticks and ratings, the 3D view and
/// the scan view, with every person replaced by a made-up climber, every copied time cut to a shifted day
/// (<see cref="DemoDates"/>) and every photo cleaned of metadata. The demo has an owner nobody signs in as, no member, no
/// invite and no key, so nobody but the app admin's create and refresh writes to it.
/// </summary>
/// <remarks>
/// It reads and writes outside any session (<see cref="RootDbContextFactory"/>), so hidden accounts' ticks and ratings
/// are left out as for any viewer. Each run is one transaction: the demo is there whole or not at all, and a refresh that
/// fails leaves the old content. Runs never overlap: one at a time in this process, and on PostgreSQL a refresh also locks
/// the demo's wall row, so a second refresh waits and then copies again over the first one's result. Both a create and a
/// refresh lock the source's wall row first (source before demo): a scan view import on the source takes the same lock
/// before it deletes files no row names, so it never deletes one the copy is about to name.
/// </remarks>
internal sealed class DemoWallCopy(RootDbContextFactory contexts, IBetaVideoStorage clipStorage, ILogger<DemoWallCopy> logger)
{
    /// <summary>The <c>wall.resync</c> reason readers get after a create or a refresh.</summary>
    public const string ResyncReason = "demo-refresh";

    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>
    /// Copies <paramref name="sourceWallId"/> into a new demo wall; refused when the wall has a demo already (checked under
    /// the source's lock, and a unique index on <see cref="Wall.DemoSourceWallId"/> backs it).
    /// </summary>
    /// <param name="sourceWallId">The wall to copy, such as The Attic.</param>
    /// <param name="live">Whether the demo gets its share token at once; else nobody reads it until it gets one.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What was made.</returns>
    public async Task<DemoCopyResult> CreateAsync(Guid sourceWallId, bool live, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            await using var db = contexts.CreateDbContext();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await WallVersionLock.TakeAsync(db, sourceWallId, ct);
            var source = await SourceAsync(db, sourceWallId, ct);
            if (await db.Walls.IgnoreQueryFilters().AnyAsync(w => w.IsDemo && w.DemoSourceWallId == sourceWallId, ct))
            {
                throw new UserFacingException("This wall has a demo already: refresh it instead.");
            }

            var owner = DemoUsers.Create(DemoUsers.OwnerName);
            db.Users.Add(owner);
            var wall = DemoWallShell.Build(source, owner.Id, live, DemoLookOver.None, await GymSwitchAsync(db, source, ct));
            db.Walls.Add(wall);
            using var feed = FeedScope.Begin(wall.Id, ResyncReason);
            var result = await SaveAsync(db, source, wall, DemoLookOver.None, ct);
            await transaction.CommitAsync(ct);
            Log("made", result, source.Id, 0);
            return result;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>
    /// Copies the demo's source again into the same demo wall: same id, same share token, new content, new pseudonyms
    /// (the old ones are deleted), and one <c>wall.resync</c> so open apps and pages reload.
    /// </summary>
    /// <param name="demoWallId">The demo wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What the demo holds now.</returns>
    public Task<DemoCopyResult> RefreshAsync(Guid demoWallId, CancellationToken ct) => RefreshAsync(demoWallId, null, ct);

    /// <summary>A refresh that first runs <paramref name="beforeCopy"/>.</summary>
    /// <param name="demoWallId">The demo wall.</param>
    /// <param name="beforeCopy">
    /// Runs in the refresh's transaction, under its locks, before the copy reads the look-over choices (the demo wall and
    /// its source are passed in): what it adds or changes is saved with the copy or not at all.
    /// </param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What the demo holds now.</returns>
    public async Task<DemoCopyResult> RefreshAsync(
        Guid demoWallId, Func<BlocwerkDbContext, Wall, Wall, CancellationToken, Task>? beforeCopy, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            await using var db = contexts.CreateDbContext();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var sourceId = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == demoWallId && w.IsDemo)
                .Select(w => w.DemoSourceWallId).FirstOrDefaultAsync(ct);
            if (sourceId is { } locked)
            {
                await WallVersionLock.TakeAsync(db, locked, ct);
            }

            await WallVersionLock.TakeAsync(db, demoWallId, ct);
            var wall = await db.Walls.IgnoreQueryFilters().FirstOrDefaultAsync(w => w.Id == demoWallId && w.IsDemo, ct)
                       ?? throw new UserFacingException("The demo wall does not exist.");
            var source = await SourceAsync(db, wall.DemoSourceWallId ?? throw new UserFacingException("The demo has no source wall."), ct);
            var clips = await ClipsOfDeletedBoulders.DeleteRowsAsync(db, db.Boulders.Where(b => b.WallId == wall.Id), logger, ct);
            var removed = await DemoWallClear.ClearAsync(db, wall.Id, wall.OwnerId, logger, ct);

            // Silent: the clear has already written the refresh's one wall.resync, so the saves add no wall rows.
            using var feed = FeedScope.BeginAccount(ResyncReason);
            if (beforeCopy is not null)
            {
                await beforeCopy(db, wall, source, ct);
                await db.SaveChangesAsync(ct);
            }

            var lookOver = await DemoLookOver.LoadAsync(db, wall.Id, ct);
            DemoWallShell.Apply(source, wall, lookOver, await GymSwitchAsync(db, source, ct));
            var result = await SaveAsync(db, source, wall, lookOver, ct);
            await transaction.CommitAsync(ct);
            ClipsOfDeletedBoulders.DeleteFiles(clipStorage, clips, logger);
            Log("refreshed", result, source.Id, removed);
            return result;
        }
        finally
        {
            Gate.Release();
        }
    }

    private static async Task<Wall> SourceAsync(BlocwerkDbContext db, Guid sourceWallId, CancellationToken ct)
    {
        var source = await db.Walls.IgnoreQueryFilters().AsNoTracking().OnlyBoards().FirstOrDefaultAsync(w => w.Id == sourceWallId, ct)
                     ?? throw new UserFacingException("The source wall does not exist.");
        return source.IsDemo ? throw new UserFacingException("A demo wall is not copied into another demo.") : source;
    }

    private static Task<bool> GymSwitchAsync(BlocwerkDbContext db, Wall source, CancellationToken ct) =>
        db.Gyms.IgnoreQueryFilters().AnyAsync(g => g.Id == source.GymId && g.OnlyOwnRunners, ct);

    /// <summary>Adds the content and saves it, under the caller's feed scope so no feed row is written per copied row.</summary>
    private static async Task<DemoCopyResult> SaveAsync(
        BlocwerkDbContext db, Wall source, Wall wall, DemoLookOver lookOver, CancellationToken ct)
    {
        var result = await DemoWallContent.AddAsync(db, source, wall, lookOver, ct);
        await db.SaveChangesAsync(ct);
        return result;
    }

    private void Log(string what, DemoCopyResult result, Guid sourceId, int removed) =>
        logger.LogInformation(
            "Demo wall {DemoWallId} {What} from {SourceWallId}: {Holds} holds, {Boulders} boulders, {People} pseudonyms ({Removed} old ones removed)",
            result.WallId, what, sourceId, result.Holds, result.Boulders, result.Pseudonyms, removed);
}
