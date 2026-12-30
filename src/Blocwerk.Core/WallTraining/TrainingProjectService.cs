// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining;

public sealed partial class TrainingProjectService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    TrainingGate gate,
    TrainingQuota quota,
    TrainingImageIntake intake,
    TrainingFileStore store,
    TrainingUploadSlots slots,
    ILogger<TrainingProjectService> logger,
    ITrainingDetectionQueue? detections = null,
    TimeProvider? time = null,
    BlocwerkSettings? settings = null) : ITrainingProjectService
{
    private const double BlurryBelow = 40;
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public async Task<IReadOnlyList<TrainingProjectItem>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.OwnerAsync(db);
        var rows = await Items(db.TrainingProjects.Where(p => p.OwnerUserId == user.Id)).ToListAsync(ct);
        return await WithStagesAsync(db, user.Id, [.. rows.OrderByDescending(p => p.CreatedAt)], ct);
    }

    public async Task<TrainingUsage> UsageAsync(CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.OwnerAsync(db);
        return await quota.UsageAsync(db, user.Id, ct);
    }

    public async Task<TrainingProjectDetail?> GetAsync(Guid projectId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.OwnerAsync(db);
        var project = await db.TrainingProjects.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == projectId && p.OwnerUserId == user.Id, ct);
        if (project is null)
        {
            return null;
        }

        var others = await db.TrainingProjects.AsNoTracking()
            .Where(p => p.OwnerUserId == user.Id && p.Id != projectId)
            .Select(p => new { p.Id, p.Title, p.State, p.DetectionState, p.CreatedAt, p.StoredBytes, p.SimilarityHash, p.MirrorSimilarityHash })
            .ToListAsync(ct);
        var similar = others
            .Where(o => PerceptualHash.Similar(project.SimilarityHash, o.SimilarityHash, o.MirrorSimilarityHash))
            .Select(o => new TrainingProjectItem(o.Id, o.Title, o.State, o.DetectionState, o.CreatedAt, o.StoredBytes))
            .ToList();
        return new TrainingProjectDetail(project, similar, project.Sharpness < BlurryBelow);
    }

    public async Task<bool> RenameAsync(Guid projectId, string title, CancellationToken ct = default)
    {
        var trimmed = title.Trim();
        if (trimmed.Length == 0)
        {
            throw new TrainingRefusedException("Give the project a name.");
        }

        return await ChangeDraftAsync(projectId, p => p.Title = trimmed[..Math.Min(trimmed.Length, 200)], ct);
    }

    public Task<bool> SaveRightsAsync(Guid projectId, TrainingRights rights, CancellationToken ct = default)
    {
        if (rights.Missing() is { } missing)
        {
            throw new TrainingRefusedException(missing);
        }

        return ChangeDraftAsync(projectId, p => rights.ApplyTo(p, clock.GetUtcNow()), ct);
    }

    public Task<bool> DeleteAsync(Guid projectId, CancellationToken ct = default) =>
        TrainingConflicts.RetryOnceAsync(() => DeleteOnceAsync(projectId, ct));

    private async Task<bool> DeleteOnceAsync(Guid projectId, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.OwnerAsync(db);

        // One serializable transaction with the reads: a first confirm committing meanwhile is seen here or fails itself.
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var project = await db.TrainingProjects.FirstOrDefaultAsync(p => p.Id == projectId && p.OwnerUserId == user.Id, ct);
        if (project is null)
        {
            return false;
        }

        // A project with confirmed versions is withdrawn instead (again on a withdrawn one, which finds nothing more):
        // its files go, its ids, hashes and dates stay, so later exports can name what to drop.
        List<string?> files;
        if (project.State == TrainingProjectState.Withdrawn || await db.TrainingBundles.AnyAsync(b => b.ProjectId == projectId, ct))
        {
            files = await TrainingWithdrawal.StripAsync(db, project, clock.GetUtcNow(), ct);
        }
        else
        {
            files = [project.ImageFile, project.PreviewFile];
            db.TrainingProjects.Remove(project);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        DeleteFiles(projectId, files.OfType<string>());
        return true;
    }

    public async Task<string?> PreviewPathAsync(Guid projectId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.OwnerAsync(db);
        var name = await db.TrainingProjects
            .Where(p => p.Id == projectId && p.OwnerUserId == user.Id)
            .Select(p => p.PreviewFile)
            .FirstOrDefaultAsync(ct);
        var path = string.IsNullOrEmpty(name) ? null : store.Files.ResolvePhysicalPath(name);
        return path is not null && File.Exists(path) ? path : null;
    }

    private async Task<bool> ChangeDraftAsync(Guid projectId, Action<TrainingProject> change, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.EnabledOwnerAsync(db, ct);
        var project = await db.TrainingProjects.FirstOrDefaultAsync(p => p.Id == projectId && p.OwnerUserId == user.Id, ct);
        // Name and source are frozen with each confirmed version: they change only on a draft.
        if (project is null || project.State != TrainingProjectState.Draft)
        {
            return false;
        }

        change(project);
        project.UpdatedAt = clock.GetUtcNow();
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Changed meanwhile (withdrawn, confirmed or renamed from another page): this change is not written.
            throw new TrainingRefusedException(TrainingConflicts.Message);
        }

        return true;
    }

    private void DeleteFiles(Guid projectId, IEnumerable<string> names)
    {
        foreach (var left in store.TryDelete(names))
        {
            logger.LogWarning("Training project {ProjectId}: file {File} could not be removed.", projectId, left);
        }
    }

    private static IQueryable<TrainingProjectItem> Items(IQueryable<TrainingProject> projects) =>
        projects.AsNoTracking()
            .Select(p => new TrainingProjectItem(p.Id, p.Title, p.State, p.DetectionState, p.CreatedAt, p.StoredBytes, null));
}
