// <copyright file="UnchangedLooks.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.OwnRunners;
using System.Collections.Concurrent;
using System.Linq.Expressions;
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
    /// <summary>
    /// The findings still to be worked out: one condition for the query and for the list's "still checking", so the
    /// list never waits for a finding the check would not take.
    /// </summary>
    public static readonly Expression<Func<WallLookOverFinding, bool>> IsUnmarked = f =>
        f.Kind == LookOverFindingKind.NotFound && f.Status == LookOverFindingStatus.Open && f.HoldKept && f.BouldersAtApply == 0
        && f.LooksUnchanged == null && f.OldHoldId != null && f.PanelId != null;

    private static readonly Func<WallLookOverFinding, bool> IsUnmarkedNow = IsUnmarked.Compile();

    /// <summary>The walls whose check runs now, whoever started it (the apply's job or the list).</summary>
    private static readonly ConcurrentDictionary<Guid, bool> Running = new();

    /// <summary>Whether this finding is still to be worked out.</summary>
    /// <param name="finding">The finding.</param>
    /// <returns>True when it is.</returns>
    public static bool Pending(WallLookOverFinding finding) => IsUnmarkedNow(finding);

    /// <summary>The findings still to be worked out.</summary>
    /// <param name="db">The context.</param>
    /// <param name="wallId">The wall.</param>
    /// <returns>The query.</returns>
    public static IQueryable<WallLookOverFinding> Unmarked(BlocwerkDbContext db, Guid wallId) =>
        db.WallLookOverFindings.Where(f => f.WallId == wallId).Where(IsUnmarked);

    /// <summary>Marks what is not marked yet, unless a check of this wall runs already: then nothing is done.</summary>
    /// <param name="open">Opens a context of its own (disposed here).</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="logger">Where a failure is logged.</param>
    /// <param name="ct">Cancellation.</param>
    /// <param name="judge">How a finding is judged; null compares the photos.</param>
    /// <returns>How many were marked as looking unchanged, or null when another check of the wall was running.</returns>
    public static async Task<int?> MarkOnceAsync(
        Func<Task<BlocwerkDbContext>> open, Guid wallId, ILogger logger, CancellationToken ct, Func<WallLookOverFinding, Task<LookVerdict?>>? judge = null)
    {
        if (!Running.TryAdd(wallId, true))
        {
            return null;
        }

        try
        {
            await using var db = await open();
            return await OwnRunnersOnlyWalls.AppliesAsync(db, wallId, ct) ? 0 : await MarkAsync(db, wallId, logger, ct, judge);
        }
        finally
        {
            Running.TryRemove(wallId, out _);
        }
    }

    /// <summary>
    /// Marks what is not marked yet, each finding on its own: one that cannot be judged is marked false (asked alone),
    /// and what was worked out is saved, so no finding is left to be tried again and again.
    /// </summary>
    /// <param name="db">The context (saved here).</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="logger">Where a failure is logged.</param>
    /// <param name="ct">Cancellation.</param>
    /// <param name="judge">How a finding is judged; null compares the photos.</param>
    /// <returns>How many were marked as looking unchanged.</returns>
    public static async Task<int> MarkAsync(
        BlocwerkDbContext db, Guid wallId, ILogger logger, CancellationToken ct, Func<WallLookOverFinding, Task<LookVerdict?>>? judge = null)
    {
        var open = await Unmarked(db, wallId).ToListAsync(ct);
        if (open.Count == 0)
        {
            return 0;
        }

        var photos = new Dictionary<Guid, SKBitmap?>();
        try
        {
            judge ??= await PhotoJudgeAsync(db, wallId, open, photos, logger, ct);
            foreach (var finding in open)
            {
                try
                {
                    finding.LooksUnchanged = await judge(finding) is { Unchanged: true };
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Could not tell whether hold {HoldId} on wall {WallId} looks unchanged; it is asked alone.", finding.HoldId, wallId);
                    finding.LooksUnchanged = false;
                }
            }

            await db.SaveChangesAsync(ct);
            return open.Count(f => f.LooksUnchanged == true);
        }
        finally
        {
            foreach (var photo in photos.Values)
            {
                photo?.Dispose();
            }
        }
    }

    /// <summary>Judges by the photos; when even the frames cannot be read, every finding counts as not comparable.</summary>
    private static async Task<Func<WallLookOverFinding, Task<LookVerdict?>>> PhotoJudgeAsync(
        BlocwerkDbContext db, Guid wallId, List<WallLookOverFinding> open, Dictionary<Guid, SKBitmap?> photos, ILogger logger, CancellationToken ct)
    {
        try
        {
            var frames = await LookOverFrameSource.LoadAsync(db, wallId, open, ct);
            return finding => JudgeAsync(db, frames, finding, photos, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not read the photo frames of wall {WallId}; its holds are asked one by one.", wallId);
            return _ => Task.FromResult<LookVerdict?>(null);
        }
    }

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
            var bytes = await db.WallPanels.AsNoTracking().Where(p => p.Id == panelId && p.PhotoRemovedAt == null).Select(p => p.Photo).FirstOrDefaultAsync(ct);
            using var decoded = bytes is null ? null : SKBitmap.Decode(bytes);
            bitmap = decoded?.Copy(SKColorType.Rgba8888);
            photos[panelId] = bitmap;
        }

        return bitmap;
    }
}
