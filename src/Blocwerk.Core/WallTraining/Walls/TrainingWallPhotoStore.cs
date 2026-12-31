// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>
/// Makes one panel photo a training photo of the wall's owner, on the same terms as an upload: drawn again without
/// metadata, within the owner's quota, no photo twice.
/// </summary>
public sealed class TrainingWallPhotoStore(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    TrainingGate gate,
    TrainingQuota quota,
    TrainingImageIntake intake,
    TrainingFileStore store,
    TrainingUploadSlots slots,
    TimeProvider? time = null)
{
    public const string PhotoChanged = "The photo was changed meanwhile. Reload the page.";

    /// <summary>Read by the owner and by the administrator who decides. It names nobody.</summary>
    public const string SourceDetail = "Stated with the wall's switch: its owner took the photos or has permission from the people who did.";

    private const int MaxTitle = 200;
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    /// <summary>The panel's training photo, and whether this call made it.</summary>
    public async Task<(Guid ProjectId, bool IsNew)> MakeAsync(TrainingWallNow wall, TrainingWallPanelNow panel, CancellationToken ct)
    {
        await using (var db = await dbContextFactory.CreateDbContextAsync(ct))
        {
            if (await ExistingAsync(db, panel.Id, ct) is { } there)
            {
                return (there, false);
            }
        }

        var image = await PrepareAsync(panel, ct);
        return await TrainingConflicts.RetryOnceAsync(() => StoreAsync(wall, panel, image, ct));
    }

    private async Task<TrainingPreparedImage> PrepareAsync(TrainingWallPanelNow panel, CancellationToken ct)
    {
        using var turn = await slots.EnterIntakeAsync(ct);
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var photo = await SamePhoto(db, panel).Select(p => p.Photo).FirstOrDefaultAsync(ct);
        return await intake.PrepareAsync(photo ?? throw new TrainingRefusedException(PhotoChanged), ct);
    }

    private async Task<(Guid ProjectId, bool IsNew)> StoreAsync(
        TrainingWallNow wall, TrainingWallPanelNow panel, TrainingPreparedImage image, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.UserAsync(db);
        var bytes = image.Image.LongLength + image.Preview.LongLength;

        // A picture they uploaded before only gets tied to the panel: that stores nothing, so a full instance allows it.
        if (await SamePictureAsync(db, user.Id, image.Hash, ct) is null)
        {
            await quota.EnsureTotalRoomAsync(db, TrainingOwner.ForUser(user.Id), bytes, ct);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        // First of all, and held until the commit: whoever ends the agreement waits for this photo, then takes it back.
        if (!await TrainingWallConsents.HoldAsync(db, wall.WallId, user.Id, ct))
        {
            throw new TrainingRefusedException(TrainingWallPhotoService.SwitchedOff);
        }

        await gate.EnsureEnabledAsync(db, user, ct);
        if (await ExistingAsync(db, panel.Id, ct) is { } there)
        {
            return (there, false);
        }

        if (!await SamePhoto(db, panel).AnyAsync(ct) || !await SameUpdateAsync(db, wall, ct))
        {
            throw new TrainingRefusedException(PhotoChanged);
        }

        if (await SamePictureAsync(db, user.Id, image.Hash, ct) is { } same)
        {
            await StandForAsync(db, same, panel.Id, ct);
            await transaction.CommitAsync(ct);
            return (same, false);
        }

        await quota.EnsureRoomAsync(db, TrainingOwner.ForUser(user.Id), bytes, ct);
        var livePanels = wall.Panels.ConvertAll(p => p.Id);
        var draft = await TrainingWallHolds.DraftAsync(db, wall.WallId, wall.Generation, livePanels, panel.Id, ct);
        var saved = new List<string>();
        try
        {
            saved.Add(await store.Files.SaveAsync(image.Image, ".jpg", ct));
            saved.Add(await store.Files.SaveAsync(image.Preview, ".jpg", ct));
            var project = image.ToProject(TrainingOwner.ForUser(user.Id), Title(wall, panel), saved[0], saved[1], clock.GetUtcNow());
            (project.SourceWallId, project.SourcePanelId, project.DraftJson) = (wall.WallId, panel.Id, draft.ToJson());

            // The switch's text says where the photos come from. Accepting the statement stays a step of the owner's.
            (project.Source, project.RightsDetail) = (TrainingSource.Permission, SourceDetail);
            db.TrainingProjects.Add(project);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return (project.Id, true);
        }
        catch
        {
            store.TryDelete(saved);
            throw;
        }
    }

    private static async Task<Guid?> ExistingAsync(BlocwerkDbContext db, Guid panelId, CancellationToken ct) =>
        await db.TrainingProjects.Where(p => p.SourcePanelId == panelId).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);

    // The same picture from an earlier update that left this panel as it was, or uploaded by hand.
    private static async Task<Guid?> SamePictureAsync(BlocwerkDbContext db, Guid userId, string hash, CancellationToken ct) =>
        await db.TrainingProjects
            .Where(p => p.OwnerUserId == userId && p.ImageHash == hash && p.State != TrainingProjectState.Withdrawn)
            .Select(p => (Guid?)p.Id)
            .FirstOrDefaultAsync(ct);

    // A hand upload of this picture stands for the panel from now on, so it is not offered again. It is not made from
    // the wall (no SourceWallId), so nothing about the wall takes it back.
    private static async Task StandForAsync(BlocwerkDbContext db, Guid projectId, Guid panelId, CancellationToken ct) =>
        await db.TrainingProjects
            .Where(p => p.Id == projectId && p.SourceWallId == null && p.SourcePanelId == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.SourcePanelId, panelId), ct);

    private static IQueryable<WallPanel> SamePhoto(BlocwerkDbContext db, TrainingWallPanelNow panel) =>
        db.WallPanels.AsNoTracking().Where(p => p.Id == panel.Id && p.PhotoRevision == panel.PhotoRevision && p.PhotoRemovedAt == null);

    // An update applied since would mix its holds with this photo, and its look-over comes first.
    private static Task<bool> SameUpdateAsync(BlocwerkDbContext db, TrainingWallNow wall, CancellationToken ct) =>
        db.Walls.IgnoreQueryFilters()
            .AnyAsync(w => w.Id == wall.WallId && w.CurrentGeneration == wall.Generation && w.LookOverPendingSince == null, ct);

    private static string Title(TrainingWallNow wall, TrainingWallPanelNow panel)
    {
        var part = wall.Panels.Count == 1 ? string.Empty : $", photo {wall.Panels.IndexOf(panel) + 1} of {wall.Panels.Count}";
        var room = Math.Min(wall.Name.Length, MaxTitle - part.Length);
        return wall.Name[..room] + part;
    }
}
