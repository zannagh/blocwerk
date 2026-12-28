// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>What can be reported in a gym's sections: a comment, a clip or a boulder, exactly as far as the reporter is shown it.</summary>
internal static partial class ContentReportTargets
{
    /// <summary>The target in a section, or null when the reporter is not shown it. A person is never one: nobody has an account there.</summary>
    /// <param name="db">A context whose <see cref="BlocwerkDbContext.CurrentUserId"/> is the reporter.</param>
    /// <param name="request">The report.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The target, or null.</returns>
    public static async Task<ContentReportTarget?> FindInSectionAsync(BlocwerkDbContext db, ContentReportRequest request, CancellationToken ct)
    {
        var id = request.TargetId;
        var found = request.Kind switch
        {
            ReportTargetKind.Comment => await db.BoulderComments.IgnoreQueryFilters().Where(c => c.Id == id)
                .Select(c => new SectionContent(c.BoulderId, c.Boulder.WallId, c.UserId, c.Text)).FirstOrDefaultAsync(ct),
            ReportTargetKind.DisputeMessage => await db.GradeDiscussionMessages.IgnoreQueryFilters().Where(m => m.Id == id)
                .Select(m => new SectionContent(m.Discussion.BoulderId, m.Discussion.Boulder.WallId, m.UserId, m.Text)).FirstOrDefaultAsync(ct),
            ReportTargetKind.BetaVideo => await db.BetaVideos.IgnoreQueryFilters().Where(v => v.Id == id).InSectionFor(db.CurrentUserId)
                .Select(v => new SectionContent(v.BoulderId, v.Boulder.WallId, v.UploadedByUserId, v.FileName)).FirstOrDefaultAsync(ct),
            ReportTargetKind.Boulder => await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == id)
                .Select(b => new SectionContent(b.Id, b.WallId, b.CreatedByUserId, b.CustomRule == null ? b.Name : b.Name + " | " + b.CustomRule)).FirstOrDefaultAsync(ct),
            _ => null,
        };
        if (found is null || !await GymClimberAccess.OpenForBoulderAsync(db, found.BoulderId, db.CurrentUserId, SectionAccess.Read, ct))
        {
            return null;
        }

        var shown = request.Kind switch
        {
            ReportTargetKind.Comment or ReportTargetKind.DisputeMessage => await SectionNames.ShowsCommentsOfAsync(db, found.AuthorId, db.CurrentUserId, ct),
            ReportTargetKind.BetaVideo => await SectionNames.ShowsClipsOfAsync(db, found.AuthorId, db.CurrentUserId, ct),
            _ => true,
        };
        return shown ? new ContentReportTarget(found.SectionId, found.AuthorId, found.Text, InSection: true) : null;
    }

    private sealed record SectionContent(Guid BoulderId, Guid SectionId, Guid AuthorId, string? Text);
}
