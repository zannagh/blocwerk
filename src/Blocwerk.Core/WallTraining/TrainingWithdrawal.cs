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
        project.UpdatedAt = now;
        return files;
    }
}
