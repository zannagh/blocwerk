// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>
/// The rules around a wall's agreement, for whoever has a transaction open. The agreement's row is the lock: making a
/// photo holds it until the photo is stored, and ending the agreement deletes it before it looks for photos. So no photo
/// can appear after its wall's photos were taken back.
/// </summary>
internal static class TrainingWallConsents
{
    /// <summary>The agreements that count: given by the person who owns the wall now.</summary>
    public static IQueryable<WallTrainingConsent> Standing(BlocwerkDbContext db, Guid wallId, Guid ownerId) =>
        db.WallTrainingConsents.IgnoreQueryFilters()
            .Where(c => c.WallId == wallId && c.GivenByUserId == ownerId && c.Wall.OwnerId == ownerId);

    /// <summary>Holds the agreement to the current text until the caller's transaction ends; false when there is none.</summary>
    public static async Task<bool> HoldAsync(BlocwerkDbContext db, Guid wallId, Guid ownerId, CancellationToken ct) =>
        await Standing(db, wallId, ownerId)
            .Where(c => c.TextVersion == TrainingWallStatement.Version)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.TextVersion, TrainingWallStatement.Version), ct) == 1;

    /// <summary>Whether a training photo may still be confirmed: an uploaded one always, a wall's while its owner agrees.</summary>
    public static async Task<bool> AllowsAsync(BlocwerkDbContext db, TrainingProject project, CancellationToken ct) =>
        project.SourceWallId is not { } wallId || await Standing(db, wallId, project.OwnerUserId ?? Guid.Empty).AnyAsync(ct);

    /// <summary>
    /// Ends the wall's agreement and takes back every training photo made from it. For switching off, and for whatever
    /// deletes a wall or gives it to somebody else. The caller has a transaction open, saves, commits and then removes
    /// the files.
    /// </summary>
    /// <returns>How many photos were taken back, and the files to remove after the commit.</returns>
    public static async Task<(int Photos, List<string?> Files)> EndAsync(BlocwerkDbContext db, Guid wallId, DateTimeOffset now, CancellationToken ct)
    {
        await db.WallTrainingConsents.IgnoreQueryFilters().Where(c => c.WallId == wallId).ExecuteDeleteAsync(ct);

        return await TakeBackAsync(db, db.TrainingProjects.Where(p => p.SourceWallId == wallId), now, ct);
    }

    /// <summary>
    /// Takes back the training photos made from these panel photos, for whoever removes, crops or replaces one. An update
    /// that left a panel as it was shows the same picture under a new panel, so the picture counts, not the panel. The
    /// agreement stays. The same terms as <see cref="EndAsync"/>, and called before the photo is changed.
    /// </summary>
    public static async Task<List<string?>> TakeBackPanelsAsync(
        BlocwerkDbContext db, Guid wallId, List<Guid> panelIds, DateTimeOffset now, CancellationToken ct)
    {
        // Waits for a photo being made right now, which holds this row, and is then seen below.
        await db.WallTrainingConsents.IgnoreQueryFilters().Where(c => c.WallId == wallId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.TextVersion, c => c.TextVersion), ct);
        var same = await db.WallPanels.IgnoreQueryFilters()
            .Where(p => p.WallId == wallId
                && db.WallPanels.IgnoreQueryFilters().Any(q => panelIds.Contains(q.Id) && q.PhotoSha256 != null && q.PhotoSha256 == p.PhotoSha256))
            .Select(p => p.Id)
            .ToListAsync(ct);
        var sources = panelIds.Union(same).ToList();
        var standing = db.TrainingProjects.Where(p => p.SourcePanelId != null && sources.Contains(p.SourcePanelId.Value));

        // A photo uploaded by hand that shows this picture stays: it only stops standing for the panel.
        await standing.Where(p => p.SourceWallId == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.SourcePanelId, (Guid?)null), ct);
        var made = standing.Where(p => p.SourceWallId == wallId);
        return (await TakeBackAsync(db, made, now, ct)).Files;
    }

    private static async Task<(int Photos, List<string?> Files)> TakeBackAsync(
        BlocwerkDbContext db, IQueryable<TrainingProject> photos, DateTimeOffset now, CancellationToken ct)
    {
        // The rows are taken before they are read: a confirm or a detection still running either committed before this
        // and is seen below, or finds its row changed and writes nothing.
        await photos.ExecuteUpdateAsync(s => s.SetProperty(p => p.UpdatedAt, now), ct);
        var files = new List<string?>();
        var projects = await photos.ToListAsync(ct);
        foreach (var project in projects)
        {
            files.AddRange(await TrainingWithdrawal.TakeBackAsync(db, project, now, ct));
        }

        return (projects.Count, files);
    }
}
