// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining;

/// <content>
/// What is left of a photo without an owner: the versions an administrator approved, which is what a training download
/// reads. The photo itself, the preview, the draft and every other version go. A photo with no approved version any
/// more (the approval taken back later) goes altogether.
/// </content>
public sealed partial class TrainingGuestService
{
    private const string OwnerlessTitle = "Photo of a visitor";

    private async Task CleanOwnerlessAsync(CancellationToken ct)
    {
        List<Guid> ownerless;
        await using (var db = dbContextFactory.CreateDbContext())
        {
            ownerless = await db.TrainingProjects
                .Where(p => p.OwnerUserId == null && p.OwnerGuestId == null
                    && (p.ImageFile != string.Empty && p.State != TrainingProjectState.Withdrawn
                        || !db.TrainingBundles.Any(b => b.ProjectId == p.Id && b.ApprovedAt != null)
                        || db.TrainingBundles.Any(b => b.ProjectId == p.Id && b.ApprovedAt == null && b.WithdrawnAt == null)))
                .Select(p => p.Id)
                .ToListAsync(ct);
        }

        foreach (var id in ownerless)
        {
            try
            {
                await CleanOneAsync(id, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Wall Training: the photo {ProjectId} without an owner could not be cleaned up now.", id);
            }
        }
    }

    private async Task CleanOneAsync(Guid projectId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var project = await db.TrainingProjects.FirstOrDefaultAsync(
            p => p.Id == projectId && p.OwnerUserId == null && p.OwnerGuestId == null, ct);
        if (project is null)
        {
            return;
        }

        var files = await KeepOnlyApprovedAsync(db, project, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        Delete(files);
    }

    // On the tracked rows; returns the files to remove once saved.
    private static async Task<List<string>> KeepOnlyApprovedAsync(BlocwerkDbContext db, TrainingProject project, CancellationToken ct)
    {
        var versions = await db.TrainingBundles.Where(b => b.ProjectId == project.Id).ToListAsync(ct);
        var approved = versions.Where(b => b.ApprovedAt != null).ToList();
        var gone = approved.Count == 0
            ? versions
            : versions.Where(b => b.ApprovedAt == null && b.WithdrawnAt == null).ToList();
        var files = new[] { project.ImageFile, project.PreviewFile }.Concat(gone.Select(v => v.File)).Where(f => f.Length > 0).ToList();
        db.TrainingBundles.RemoveRange(gone);

        // Who gave permission is often another person's name. It is in the row only, never in the zip.
        approved.ForEach(b => b.RightsDetail = null);
        if (approved.Count == 0)
        {
            db.TrainingProjects.Remove(project);
        }
        else if (project.State != TrainingProjectState.Withdrawn)
        {
            Blank(project, approved.Sum(b => b.SizeBytes));
        }

        return files;
    }

    private static void Blank(TrainingProject project, long keptBytes)
    {
        project.State = TrainingProjectState.Confirmed;
        project.Title = OwnerlessTitle;
        project.ImageFile = string.Empty;
        project.PreviewFile = string.Empty;
        project.DraftJson = null;
        project.ProposalJson = null;
        project.DetectionError = null;
        project.RightsDetail = null;
        project.LicenceName = null;
        project.LicenceText = null;
        project.AuthorCredit = null;
        project.StoredBytes = keptBytes;
    }
}
