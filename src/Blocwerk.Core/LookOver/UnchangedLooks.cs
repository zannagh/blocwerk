// <copyright file="UnchangedLooks.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace Blocwerk.Core.LookOver;

/// <summary>
/// Works out <see cref="WallLookOverFinding.LooksUnchanged"/> for the open holds the update could not find that no
/// boulder used, once each: right after an update is applied (the background job that finishes it), and in the
/// background when the look-over list finds some not worked out yet (an update applied another way). Each photo is
/// decoded once per call. A hold whose pictures cannot be compared (a photo missing, the spot off the photo) is marked
/// false and stays a question of its own; a failure never fails anything, the holds are then asked one by one.
/// </summary>
internal static class UnchangedLooks
{
    /// <summary>Marks what is not marked yet.</summary>
    /// <param name="db">The context (saved here when anything was marked).</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="logger">Where a failure is logged.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>How many were marked as looking unchanged.</returns>
    public static async Task<int> MarkAsync(BlocwerkDbContext db, Guid wallId, ILogger logger, CancellationToken ct)
    {
        var photos = new Dictionary<Guid, SKBitmap?>();
        try
        {
            var open = await Unmarked(db, wallId).ToListAsync(ct);
            if (open.Count == 0)
            {
                return 0;
            }

            var frames = await LookOverFrameSource.LoadAsync(db, wallId, open, ct);
            foreach (var finding in open)
            {
                finding.LooksUnchanged = await JudgeAsync(db, frames, finding, photos, ct) is { Unchanged: true };
            }

            await db.SaveChangesAsync(ct);
            return open.Count(f => f.LooksUnchanged == true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not tell which holds the update could not find look unchanged on wall {WallId}; they are asked one by one.", wallId);
            return 0;
        }
        finally
        {
            foreach (var photo in photos.Values)
            {
                photo?.Dispose();
            }
        }
    }

    /// <summary>The findings still to be worked out.</summary>
    /// <param name="db">The context.</param>
    /// <param name="wallId">The wall.</param>
    /// <returns>The query.</returns>
    public static IQueryable<WallLookOverFinding> Unmarked(BlocwerkDbContext db, Guid wallId) =>
        db.WallLookOverFindings.Where(f => f.WallId == wallId && f.Kind == LookOverFindingKind.NotFound && f.Status == LookOverFindingStatus.Open
            && f.HoldKept && f.BouldersAtApply == 0 && f.LooksUnchanged == null && f.OldHoldId != null && f.PanelId != null);

    private static async Task<LookVerdict?> JudgeAsync(
        BlocwerkDbContext db, LookOverFrameSource frames, WallLookOverFinding finding, Dictionary<Guid, SKBitmap?> photos, CancellationToken ct)
    {
        if (frames.Hold(finding.OldHoldId) is not { WallPanelId: { } oldPanel } old || frames.Before(finding) is not { } before || frames.Now(finding) is not { } now
            || await PhotoAsync(db, oldPanel, photos, ct) is not { } oldPhoto || await PhotoAsync(db, finding.PanelId!.Value, photos, ct) is not { } newPhoto)
        {
            return null;
        }

        if (now.CentreX < 0 || now.CentreY < 0 || now.CentreX >= newPhoto.Width || now.CentreY >= newPhoto.Height || before.RingPx <= 0)
        {
            return null;
        }

        var outline = old.ShapePoints?.Select(p => (p.Dx * oldPhoto.Width, p.Dy * oldPhoto.Height)).ToList();
        return UnchangedLook.Compare(
            oldPhoto, (before.CentreX, before.CentreY), before.RingPx, newPhoto, (now.CentreX, now.CentreY), now.RingPx / before.RingPx, outline);
    }

    private static async Task<SKBitmap?> PhotoAsync(BlocwerkDbContext db, Guid panelId, Dictionary<Guid, SKBitmap?> photos, CancellationToken ct)
    {
        if (!photos.TryGetValue(panelId, out var bitmap))
        {
            var bytes = await db.WallPanels.AsNoTracking().Where(p => p.Id == panelId).Select(p => p.Photo).FirstOrDefaultAsync(ct);
            using var decoded = bytes is null ? null : SKBitmap.Decode(bytes);
            bitmap = decoded?.Copy(SKColorType.Rgba8888);
            photos[panelId] = bitmap;
        }

        return bitmap;
    }
}
