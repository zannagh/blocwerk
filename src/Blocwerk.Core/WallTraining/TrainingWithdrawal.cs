// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

/// <summary>What withdrawing leaves of a training photo: ids, hashes and dates, nothing else.</summary>
public static class TrainingWithdrawal
{
    public const string Title = "Withdrawn photo";

    /// <summary>
    /// Takes one photo back on the caller's tracked rows (no save): withdrawn when it has versions, so later exports can
    /// name what to drop (again on a withdrawn one, which finds nothing more), else deleted. Returns the files to remove
    /// once saved.
    /// </summary>
    public static async Task<List<string?>> TakeBackAsync(BlocwerkDbContext db, TrainingProject project, DateTimeOffset now, CancellationToken ct)
    {
        if (project.State == TrainingProjectState.Withdrawn || await db.TrainingBundles.AnyAsync(b => b.ProjectId == project.Id, ct))
        {
            return await StripAsync(db, project, now, ct);
        }

        db.TrainingProjects.Remove(project);
        return [project.ImageFile, project.PreviewFile];
    }

    /// <summary>
    /// Marks the project and its versions withdrawn and blanks everything but ids, hashes and dates, on the caller's
    /// tracked rows (no save); returns the files to remove once saved. On a withdrawn project it finds nothing more.
    /// </summary>
    public static async Task<List<string?>> StripAsync(BlocwerkDbContext db, TrainingProject project, DateTimeOffset now, CancellationToken ct)
    {
        var files = new List<string?> { project.ImageFile, project.PreviewFile };
        foreach (var bundle in await db.TrainingBundles.Where(b => b.ProjectId == project.Id).ToListAsync(ct))
        {
            files.Add(bundle.File);
            bundle.File = string.Empty;
            bundle.WithdrawnAt ??= now;
            bundle.Source = null;
            bundle.RightsDetail = null;
            bundle.LicenceName = null;
            bundle.LicenceText = null;
            bundle.AuthorCredit = null;
            bundle.RejectionReason = null;
        }

        project.State = TrainingProjectState.Withdrawn;
        project.Title = Title;
        project.ImageFile = string.Empty;
        project.PreviewFile = string.Empty;
        project.DraftJson = null;
        project.ProposalJson = null;
        project.RightsDetail = null;
        project.LicenceName = null;
        project.LicenceText = null;
        project.AuthorCredit = null;
        project.DetectionError = null;
        project.StoredBytes = 0;
        project.SourceWallId = null;
        project.SourcePanelId = null;
        project.UpdatedAt = now;
        return files;
    }
}
