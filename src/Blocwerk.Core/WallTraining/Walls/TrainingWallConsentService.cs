// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining.Walls;

public sealed class TrainingWallConsentService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    TrainingGate gate,
    TrainingFileStore store,
    ILogger<TrainingWallConsentService> logger,
    TimeProvider? time = null) : ITrainingWallConsentService
{
    public const string OwnerOnly = "Only the wall's owner can change this.";
    public const string NotThisWall = "No training photos can be made from this wall.";
    public const string OtherText = "The text has changed. Reload the page and read it again.";

    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public async Task<TrainingWallConsentState?> GetAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        User user;
        try
        {
            user = await gate.OwnerAsync(db);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or KioskRestrictedException
            or ApiKeySessionRestrictedException or UserFacingException)
        {
            return null;
        }

        if (!await Usable(db, wallId).AnyAsync(w => w.OwnerId == user.Id, ct))
        {
            return null;
        }

        var consent = await TrainingWallConsents.Standing(db, wallId, user.Id).AsNoTracking().FirstOrDefaultAsync(ct);
        var enabled = await IsEnabledAsync(db, user, ct);
        if (consent is null && !enabled)
        {
            return null;
        }

        var photos = await db.TrainingProjects.CountAsync(p => p.SourceWallId == wallId && p.OwnerUserId == user.Id, ct);
        return new TrainingWallConsentState(
            consent is not null, consent?.GivenAt, consent is not null && consent.TextVersion != TrainingWallStatement.Version, enabled, photos);
    }

    public async Task SwitchOnAsync(Guid wallId, int textVersion, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.EnabledOwnerAsync(db, ct);
        await EnsureOwnerAsync(db, wallId, user.Id, ct);
        if (!await Usable(db, wallId).AnyAsync(ct))
        {
            throw new TrainingRefusedException(NotThisWall);
        }

        if (textVersion != TrainingWallStatement.Version)
        {
            throw new TrainingRefusedException(OtherText);
        }

        if (await TrainingWallConsents.Standing(db, wallId, user.Id).AnyAsync(c => c.TextVersion == textVersion, ct))
        {
            return;
        }

        try
        {
            await AgreeAsync(db, wallId, user.Id, ct);
        }
        catch (DbUpdateException) when (!ct.IsCancellationRequested)
        {
            // The same owner may have switched it on in another tab a moment earlier: that is what was asked for.
            await using var fresh = await dbContextFactory.CreateDbContextAsync(ct);
            if (!await TrainingWallConsents.Standing(fresh, wallId, user.Id).AnyAsync(c => c.TextVersion == textVersion, ct))
            {
                throw;
            }
        }
    }

    public Task<int> SwitchOffAsync(Guid wallId, CancellationToken ct = default) =>
        TrainingConflicts.RetryOnceAsync(() => SwitchOffOnceAsync(wallId, ct));

    private async Task<int> SwitchOffOnceAsync(Guid wallId, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.OwnerAsync(db);
        await EnsureOwnerAsync(db, wallId, user.Id, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var (photos, files) = await TrainingWallConsents.EndAsync(db, wallId, clock.GetUtcNow(), ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        RemoveFiles(wallId, files);
        logger.LogInformation("Wall {WallId}: training switched off, {Photos} photo(s) taken back.", wallId, photos);
        return photos;
    }

    private async Task AgreeAsync(BlocwerkDbContext db, Guid wallId, Guid userId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // An earlier owner's agreement counts for nothing any more, and nothing made under it may stay.
        List<string?> files = [];
        if (await db.WallTrainingConsents.IgnoreQueryFilters().AnyAsync(c => c.WallId == wallId && c.GivenByUserId != userId, ct))
        {
            (_, files) = await TrainingWallConsents.EndAsync(db, wallId, clock.GetUtcNow(), ct);
        }

        var row = await db.WallTrainingConsents.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.WallId == wallId, ct);
        if (row is null)
        {
            row = new WallTrainingConsent { WallId = wallId, GivenByUserId = userId };
            db.WallTrainingConsents.Add(row);
        }

        (row.GivenAt, row.TextVersion) = (clock.GetUtcNow(), TrainingWallStatement.Version);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        RemoveFiles(wallId, files);
        logger.LogInformation("Wall {WallId}: training switched on by its owner, text {Version}.", wallId, row.TextVersion);
    }

    private void RemoveFiles(Guid wallId, IEnumerable<string?> files)
    {
        foreach (var left in store.TryDelete(files))
        {
            logger.LogWarning("Wall {WallId}: its training photos were taken back, but the file {File} could not be removed.", wallId, left);
        }
    }

    /// <summary>A person's own wall: a gym's section has no photos of its own, and the demo wall is a copy.</summary>
    private static IQueryable<Wall> Usable(BlocwerkDbContext db, Guid wallId) =>
        db.Walls.IgnoreQueryFilters().OnlyBoards().Where(w => w.Id == wallId && !w.IsDemo);

    private static async Task EnsureOwnerAsync(BlocwerkDbContext db, Guid wallId, Guid userId, CancellationToken ct)
    {
        if (!await db.Walls.IgnoreQueryFilters().OnlyBoards().AnyAsync(w => w.Id == wallId && w.OwnerId == userId, ct))
        {
            throw new UnauthorizedAccessException(OwnerOnly);
        }
    }

    private static async Task<bool> IsEnabledAsync(BlocwerkDbContext db, User user, CancellationToken ct)
    {
        try
        {
            await TrainingGate.EnsureEnabledAsync(db, user, ct);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
