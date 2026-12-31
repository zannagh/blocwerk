// <copyright file="WallShapeRecognitionJob.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Recognition.Remote;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// One background run of the wall-update shape recognition: works out the targets, then per staged panel
/// outlines its targets in small batches (one <see cref="IHoldOutlineBatch"/> call each), writing a proposal per hold
/// and the progress counter after every batch. A hold that already has a proposal is skipped, so a restarted
/// run resumes where the last one stopped. Only proposal rows and the session's run fields are written. Through the
/// recognition queue (<see cref="QueuedHoldOutlineBatch"/>) a panel is one background <c>outline-holds</c> job instead,
/// awaited without a gate slot, and its rows are written in the same batches.
/// </summary>
internal sealed class WallShapeRecognitionJob
{
    /// <summary>Holds per SaveChanges (and per progress tick).</summary>
    public const int BatchSize = 20;

    private readonly RootDbContextFactory factory;
    private readonly IHoldOutlineBatch outlines;
    private readonly IImageRecognitionGate? recognitionGate;
    private readonly ILogger logger;

    public WallShapeRecognitionJob(RootDbContextFactory factory, IHoldOutlineBatch outlines, IImageRecognitionGate? recognitionGate, ILogger logger)
    {
        this.recognitionGate = recognitionGate;
        this.factory = factory;
        this.outlines = outlines;
        this.logger = logger;
    }

    public async Task RunAsync(Guid sessionId, CancellationToken ct)
    {
        try
        {
            await RunCoreAsync(sessionId, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Skipped (or the host is stopping): whoever cancelled owns the status.
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Shape recognition failed for wall update session {SessionId}", sessionId);
            await MarkFailedAsync(sessionId, ex.Message);
        }
    }

    /// <summary>Turns one hold's outline (of its <see cref="HoldOutlineUpgradePlanner.SeedFor"/> seed) into a proposal row.</summary>
    internal static WallUpdateShapeProposal Propose(
        HoldOutlineBatchResult photo, HoldOutlineResult result, Guid sessionId, Guid panelId, ShapeTarget target)
    {
        var seed = HoldOutlineUpgradePlanner.SeedFor(target.Hold);
        var outcome = HoldOutlineUpgradePlanner.Classify(target.Hold, result, seed, photo.ImageWidth, photo.ImageHeight);
        var contour = outcome == HoldOutlineUpgradeOutcome.Outline;
        return new WallUpdateShapeProposal
        {
            SessionId = sessionId,
            HoldId = target.Hold.Id,
            PanelId = panelId,
            Reason = target.Reason,
            Method = contour ? result.Method : HoldOutlineMethod.CircleFallback,
            Confidence = contour ? result.Confidence : Math.Min(result.Confidence, 0.2),
            AnchorX = result.AnchorX,
            AnchorY = result.AnchorY,
            ImageWidth = photo.ImageWidth,
            ImageHeight = photo.ImageHeight,
            ShapeJson = contour ? ShapeJson.Write(result.ShapePoints) : null,
            HolesJson = contour ? ShapeJson.WriteRings(result.ShapeHoles) : null,
            PreviousShapeJson = ShapeJson.Write(target.PreviousShape),
        };
    }

    private async Task RunCoreAsync(Guid sessionId, CancellationToken ct)
    {
        await using var db = factory.CreateDbContext();
        db.CurrentUserId = Guid.Empty;
        var session = await db.WallUpdateSessions.FirstOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session is null || session.Status != WallUpdateSessionStatus.Open || session.ShapeStatus != ShapeRecognitionStatus.Running)
        {
            return;
        }

        var started = DateTimeOffset.UtcNow;
        var (targets, skippedManual) = await ShapeRecognitionTargets.LoadAsync(db, session, ct);
        var already = await db.WallUpdateShapeProposals.CountAsync(p => p.SessionId == sessionId, ct);
        session.ShapeTotal = already + targets.Count;
        session.ShapeDone = already;
        session.ShapeSkippedManual = skippedManual;
        await db.SaveChangesAsync(ct);

        using var recognitionWall = RecognitionWallScope.Begin(session.WallId);
        RecognitionWallScope.AskedBy(session.LastActiveByUserId ?? session.CreatedByUserId);
        foreach (var panel in targets.GroupBy(t => t.Hold.WallPanelId!.Value))
        {
            if (!await OutlinePanelAsync(db, session, panel.Key, panel.ToList(), ct))
            {
                return;
            }
        }

        session.ShapeStatus = ShapeRecognitionStatus.Completed;
        session.ShapeFinishedAt = DateTimeOffset.UtcNow;

        // A finished run is ready for review: advance the cursor as the wizard's own "Review" button would, so
        // an update driven over the API (nobody on the page) reopens on the review.
        if (session.Phase == WallUpdatePhase.Shapes)
        {
            WallUpdateSessions.MovePhase(
                session, WallUpdatePhase.ShapeReview, 0, session.LastActiveByUserId ?? session.CreatedByUserId ?? Guid.Empty);
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "Shape recognition for session {SessionId}: {Count} holds outlined in {Seconds:F1}s ({Manual} hand-drawn skipped)",
            sessionId, targets.Count, (DateTimeOffset.UtcNow - started).TotalSeconds, skippedManual);
    }

    /// <summary>Outlines one panel's targets. False when the session stopped being ours mid-run.</summary>
    private async Task<bool> OutlinePanelAsync(
        BlocwerkDbContext db, WallUpdateSession session, Guid panelId, List<ShapeTarget> targets, CancellationToken ct)
    {
        var bytes = await db.WallPanels.AsNoTracking()
            .Where(p => p.Id == panelId)
            .Select(p => p.StagedPhoto)
            .FirstOrDefaultAsync(ct);
        if (bytes is null || ImagePixelLimit.IsTooLarge(bytes))
        {
            logger.LogWarning("Shape recognition: staged photo of panel {PanelId} missing or too large; its holds keep their shapes", panelId);
            session.ShapeDone += targets.Count;
            await db.SaveChangesAsync(ct);
            return true;
        }

        var queued = outlines is QueuedHoldOutlineBatch q
            ? await q.OutlineInBackgroundAsync(
                bytes, targets.Select(t => HoldOutlineUpgradePlanner.SeedFor(t.Hold)).ToList(), HoldOutlineBatchOptions.Separately, $"shape-outlines:{session.Id:N}:{panelId:N}", ct)
            : null;

        // In the app the slot is taken here, in this flow, so every batch below sees it as its own; it is held for the whole
        // panel, including the short progress saves between batches.
        using var lease = queued is not null || recognitionGate is null ? null : await recognitionGate.EnterAsync("shape-recognition", ct);
        var done = 0;
        foreach (var batch in targets.Chunk(BatchSize))
        {
            var photo = queued is null
                ? await outlines.OutlineAsync(bytes, batch.Select(t => HoldOutlineUpgradePlanner.SeedFor(t.Hold)).ToList(), HoldOutlineBatchOptions.Separately, ct)
                : queued with { Outlines = queued.Outlines.Skip(done).Take(batch.Length).ToList() };
            done += batch.Length;
            var rows = batch.Select((t, i) => Propose(photo, photo.Outlines[i], session.Id, panelId, t)).ToList();
            await db.Entry(session).ReloadAsync(ct);
            if (session.Status != WallUpdateSessionStatus.Open || session.ShapeStatus != ShapeRecognitionStatus.Running)
            {
                return false;
            }

            db.WallUpdateShapeProposals.AddRange(rows);
            session.ShapeDone += rows.Count;
            await db.SaveChangesAsync(ct);
        }

        await ResolvePanelOverlapsAsync(db, session.Id, panelId, targets[0].Hold.Generation, ct);
        return true;
    }

    /// <summary>
    /// With the whole panel recognised (also after a resumed run: it is idempotent), clips or circles every
    /// proposal that would overlap another staged hold, so the reviewer never sees an overlap.
    /// </summary>
    private async Task ResolvePanelOverlapsAsync(BlocwerkDbContext db, Guid sessionId, Guid panelId, int generation, CancellationToken ct)
    {
        var proposals = await db.WallUpdateShapeProposals.Where(p => p.SessionId == sessionId && p.PanelId == panelId).ToListAsync(ct);
        if (proposals.Count == 0)
        {
            return;
        }

        var holds = await db.Holds.AsNoTracking().Where(h => h.WallPanelId == panelId && h.Generation == generation).ToListAsync(ct);
        var first = proposals[0];
        var aspect = first.ImageHeight > 0 ? (double)first.ImageWidth / first.ImageHeight : 1;
        var changed = ShapeProposalOverlaps.Resolve(holds, proposals, aspect);
        if (changed > 0)
        {
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Shape recognition: {Changed} proposals on panel {PanelId} clipped or turned into circles to avoid overlaps", changed, panelId);
        }
    }

    private async Task MarkFailedAsync(Guid sessionId, string message)
    {
        try
        {
            await using var db = factory.CreateDbContext();
            db.CurrentUserId = Guid.Empty;
            var session = await db.WallUpdateSessions.FirstOrDefaultAsync(s => s.Id == sessionId);
            if (session is null || session.ShapeStatus != ShapeRecognitionStatus.Running)
            {
                return;
            }

            session.ShapeStatus = ShapeRecognitionStatus.Failed;
            session.ShapeError = message.Length > 500 ? message[..500] : message;
            session.ShapeFinishedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not record the failed shape recognition of session {SessionId}", sessionId);
        }
    }
}
