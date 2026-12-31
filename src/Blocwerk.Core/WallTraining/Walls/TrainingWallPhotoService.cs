// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining.Walls;

public sealed class TrainingWallPhotoService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    TrainingGate gate,
    TrainingWallPhotoStore photos,
    TrainingUploadSlots slots,
    ITrainingDetectionQueue detections,
    ILogger<TrainingWallPhotoService> logger) : ITrainingWallPhotoService
{
    public const string SwitchedOff = "Training photos are switched off for this wall.";
    public const string NotFinished = "Finish looking over the wall first.";
    public const string UpdatedMeanwhile = "The wall was updated meanwhile. Reload the page.";
    public const string NoPhotos = "This wall has no panel photos to use.";

    public async Task<TrainingWallOffer?> OfferAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        User user;
        try
        {
            user = await gate.EnabledUserAsync(db, ct);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or KioskRestrictedException
            or ApiKeySessionRestrictedException or UserFacingException)
        {
            return null;
        }

        var (_, wall) = await ReadAsync(db, wallId, user.Id, ct);
        if (wall is null)
        {
            return null;
        }

        var ids = wall.Panels.ConvertAll(p => p.Id);
        var made = await MadeAsync(db, wallId, ids, ct);
        var offered = new List<TrainingWallPanel>();
        foreach (var panel in wall.Panels)
        {
            var holds = (await TrainingWallHolds.DraftAsync(db, wallId, wall.Generation, ids, panel.Id, ct)).Holds;
            offered.Add(new TrainingWallPanel(
                panel.Id, panel.Col, panel.Row, holds.Count, holds.Count(h => h.Vouched != true), made.TryGetValue(panel.Id, out var id) ? id : null));
        }

        return new TrainingWallOffer(wall.Generation, offered);
    }

    public async Task<TrainingWallPhotosResult> MakeAsync(Guid wallId, int generation, CancellationToken ct = default)
    {
        var (userId, wall) = await OpenAsync(wallId, generation, ct);

        // The person's one upload at a time counts here too: a second tap during the first is told so.
        using var mine = slots.EnterUser(userId);
        var (made, there, refused) = (new List<Guid>(), new List<Guid>(), new List<TrainingWallRefusal>());
        foreach (var panel in wall.Panels)
        {
            try
            {
                var (id, isNew) = await photos.MakeAsync(wall, panel, ct);
                (isNew ? made : there).Add(id);
                if (isNew)
                {
                    detections.Enqueue(id, userId);
                }
            }
            catch (TrainingRefusedException ex)
            {
                refused.Add(new TrainingWallRefusal(panel.Id, ex.Message));
            }
        }

        logger.LogInformation(
            "Wall {WallId}: {Made} training photo(s) made, {There} already there, {Refused} refused.", wallId, made.Count, there.Count, refused.Count);
        return new TrainingWallPhotosResult(made, there, refused);
    }

    /// <summary>The training photo of each panel, also when it was made from the same picture under an earlier panel.</summary>
    private static async Task<Dictionary<Guid, Guid>> MadeAsync(BlocwerkDbContext db, Guid wallId, List<Guid> panels, CancellationToken ct)
    {
        var rows = await (
            from live in db.WallPanels.AsNoTracking()
            from source in db.WallPanels.AsNoTracking()
            join project in db.TrainingProjects.AsNoTracking() on source.Id equals project.SourcePanelId
            where panels.Contains(live.Id) && source.WallId == wallId
                && (source.Id == live.Id || (source.PhotoSha256 != null && source.PhotoSha256 == live.PhotoSha256))
            select new { live.Id, ProjectId = project.Id }).ToListAsync(ct);
        return rows.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First().ProjectId);
    }

    private async Task<(Guid UserId, TrainingWallNow Wall)> OpenAsync(Guid wallId, int generation, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.EnabledUserAsync(db, ct);
        var (refusal, wall) = await ReadAsync(db, wallId, user.Id, ct);
        if (wall is null)
        {
            throw new TrainingRefusedException(refusal ?? SwitchedOff);
        }

        return wall.Generation == generation ? (user.Id, wall) : throw new TrainingRefusedException(UpdatedMeanwhile);
    }

    /// <summary>The wall as it is now, or why it gives no training photos.</summary>
    private static async Task<(string? Refusal, TrainingWallNow? Wall)> ReadAsync(BlocwerkDbContext db, Guid wallId, Guid userId, CancellationToken ct)
    {
        if (await OwnRunnersOnlyWalls.AppliesAsync(db, wallId, ct))
        {
            return (OwnRunnersOnlyException.Text, null);
        }

        var agreed = await TrainingWallConsents.Standing(db, wallId, userId).AnyAsync(c => c.TextVersion == TrainingWallStatement.Version, ct);
        var wall = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.Id == wallId && w.Kind == WallKind.Board && !w.IsDemo)
            .Select(w => new { w.Name, w.CurrentGeneration, w.LookOverPendingSince })
            .FirstOrDefaultAsync(ct);
        if (!agreed || wall is null)
        {
            return (SwitchedOff, null);
        }

        if (wall.LookOverPendingSince is not null)
        {
            return (NotFinished, null);
        }

        // A photo somebody had removed is a grey picture since: nothing to learn from.
        var live = await LiveWallHolds.LoadPanelIdsAsync(db, wallId, ct);
        var panels = await db.WallPanels.AsNoTracking()
            .Where(p => live.Contains(p.Id) && p.PhotoRemovedAt == null)
            .OrderBy(p => p.Row).ThenBy(p => p.Col)
            .Select(p => new TrainingWallPanelNow(p.Id, p.Col, p.Row, p.PhotoRevision))
            .ToListAsync(ct);
        return panels.Count == 0 ? (NoPhotos, null) : (null, new TrainingWallNow(wallId, wall.Name, wall.CurrentGeneration, panels));
    }
}
