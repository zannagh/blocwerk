// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// Finds a reported thing the reporter can see: on a wall whose membership filter lets them in (so a kiosk tablet, a
/// share link and the demo wall reach nothing). A person must be a member or the owner of the named wall. The filters stay
/// on (no IgnoreQueryFilters): that would drop the wall filter inside the subquery too.
/// </summary>
internal static partial class ContentReportTargets
{
    /// <summary>The target, or null when the reporter cannot see it.</summary>
    /// <param name="db">A context whose <see cref="BlocwerkDbContext.CurrentUserId"/> is the reporter.</param>
    /// <param name="request">The report.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The target, or null.</returns>
    public static Task<ContentReportTarget?> FindAsync(BlocwerkDbContext db, ContentReportRequest request, CancellationToken ct)
    {
        var id = request.TargetId;
        return request.Kind switch
        {
            ReportTargetKind.Comment => db.BoulderComments
                .Where(c => c.Id == id && db.Walls.Any(w => w.Id == c.Boulder.WallId))
                .Select(c => new ContentReportTarget(c.Boulder.WallId, c.UserId, c.Text))
                .FirstOrDefaultAsync(ct),
            ReportTargetKind.DisputeMessage => db.GradeDiscussionMessages
                .Where(m => m.Id == id && db.Walls.Any(w => w.Id == m.Discussion.Boulder.WallId))
                .Select(m => new ContentReportTarget(m.Discussion.Boulder.WallId, m.UserId, m.Text))
                .FirstOrDefaultAsync(ct),
            ReportTargetKind.BetaVideo => db.BetaVideos
                .Where(v => v.Id == id && db.Walls.Any(w => w.Id == v.Boulder.WallId))
                .Select(v => new ContentReportTarget(v.Boulder.WallId, v.UploadedByUserId, v.FileName))
                .FirstOrDefaultAsync(ct),
            ReportTargetKind.GalleryImage => db.WallImages
                .Where(i => i.Id == id && db.Walls.Any(w => w.Id == i.WallId))
                .Select(i => new ContentReportTarget(i.WallId, null, i.Caption))
                .FirstOrDefaultAsync(ct),
            ReportTargetKind.Boulder => db.Boulders
                .Where(b => b.Id == id && db.Walls.Any(w => w.Id == b.WallId))
                .Select(b => new ContentReportTarget(b.WallId, b.CreatedByUserId, b.CustomRule == null ? b.Name : b.Name + " | " + b.CustomRule))
                .FirstOrDefaultAsync(ct),
            ReportTargetKind.AccessRequest => db.WallAccessRequests
                .Where(r => r.Id == id && r.Status == AccessRequestStatus.Pending && db.Walls.Any(w => w.Id == r.WallId))
                .Select(r => new ContentReportTarget(r.WallId, r.UserId, r.Note))
                .FirstOrDefaultAsync(ct),

            // Only the owner's own gym names a person, for the refusal of one's own content: the report is about the gym.
            ReportTargetKind.Gym => db.Gyms
                .Where(g => g.Id == id && !g.IsHidden)
                .Select(g => new ContentReportTarget(null, g.OwnerId == db.CurrentUserId ? g.OwnerId : null, g.Name + " | " + g.Address, g.Id))
                .FirstOrDefaultAsync(ct),
            ReportTargetKind.Person => FindPersonAsync(db, id, request.WallId, ct),
            _ => Task.FromResult<ContentReportTarget?>(null),
        };
    }

    /// <summary>Cuts a snapshot to the stored length.</summary>
    /// <param name="text">The text, or null.</param>
    /// <returns>The text, at most <see cref="ContentReport.SnapshotMaxLength"/> characters.</returns>
    public static string? Clip(string? text) =>
        text is { Length: > ContentReport.SnapshotMaxLength } ? text[..ContentReport.SnapshotMaxLength] : text;

    private static async Task<ContentReportTarget?> FindPersonAsync(BlocwerkDbContext db, Guid userId, Guid? wallId, CancellationToken ct)
    {
        if (wallId is not { } wall || !await db.Walls.AnyAsync(w => w.Id == wall, ct))
        {
            return null;
        }

        var onWall = await db.WallMembers.IgnoreQueryFilters().AnyAsync(m => m.WallId == wall && m.UserId == userId, ct)
                     || await db.Walls.IgnoreQueryFilters().AnyAsync(w => w.Id == wall && w.OwnerId == userId, ct)
                     || await Access.GymWallAccess.RoleAsync(db, wall, userId, ct) is not null;
        var person = onWall
            ? await db.Users.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.DeletedAt == null, ct)
            : null;
        return person is null ? null : new ContentReportTarget(wall, person.Id, person.Name);
    }
}
