// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldStacks;
using Blocwerk.Core.Recognition.Remote;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    private static readonly Capture.Replay.KeyedAsyncLocks<Guid> CreationLocks = new();

    public Task<Wall> CreateFromFormAsync(Guid key, string name, string? description, int angle, byte[]? photo,
        string? contentType, bool autoDetect, CancellationToken ct, Gyms.GymWallPlacement? gym = null) =>
        CreationLocks.RunAsync(key, async () =>
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
            KioskGuard.EnsureNotKiosk(_kioskContext, db, "Creating a wall");
            var existing = await db.Walls.IgnoreQueryFilters().SingleOrDefaultAsync(w => w.Id == key && w.OwnerId == user.Id, ct);
            if (existing != null)
            {
                if (jobs?.Get(key) == null && await PendingPanels(db).AnyAsync(p => p.WallId == key, ct))
                {
                    QueueDetection(key);
                }

                return existing;
            }

            var wall = await CreateCoreAsync(name, description, angle, photo, contentType, ct, key, autoDetect, gym);
            if (photo != null && autoDetect)
            {
                QueueDetection(wall.Id);
            }

            return wall;
        }, ct);

    public async Task RetryInitialDetectionAsync(Guid wallId)
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        KioskGuard.EnsureNotKiosk(_kioskContext, db, "Retrying hold detection");
        await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, default);
        if (await PendingPanels(db).AnyAsync(p => p.WallId == wallId))
        {
            QueueDetection(wallId);
        }
    }

    internal static IQueryable<WallPanel> PendingPanels(BlocwerkDbContext db) =>
        db.WallPanels.Where(p => p.PendingDetectionRevision == p.PhotoRevision && p.Photo != null
            && p.Generation == p.Wall.CurrentGeneration && p.Col == 0 && p.Row == 0);

    internal void QueueDetection(Guid id)
    {
        var factory = scopes ?? throw new InvalidOperationException("Background scope unavailable.");
        jobs!.TryStart(id, async (progress, token) =>
        {
            await using var scope = factory.CreateAsyncScope();
            var service = (WallService)scope.ServiceProvider.GetRequiredService<IWallService>();
            progress.Report(new HoldSearchProgress(0, 0));
            await using var db = await service._dbContextFactory.CreateDbContextAsync(token);
            var wall = await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == id, token);
            var kept = await service.DetectFirstPhotoAsync(wall, token);
            if (kept.HasValue && service._pushNotificationService != null)
            {
                await service._pushNotificationService.NotifyInitialPhotoReadyAsync(id);
            }

            return new HoldProposalRunResult(1, kept ?? 0, 0, 0, kept ?? 0, "initial photo");
        }, out _, initialPhoto: true);
    }

    private async Task<int?> DetectFirstPhotoAsync(Wall wall, CancellationToken ct)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        db.CurrentUserId = wall.OwnerId;
        var original = await PendingPanels(db).Where(p => p.WallId == wall.Id)
            .Select(p => new { p.Id, p.PhotoRevision, p.Photo }).SingleOrDefaultAsync(ct);
        if (original == null)
        {
            return null;
        }

        var (holds, kept) = await DetectPhotoAsync(db, wall, original.Photo!, ct, initial: true);
        holds.RemoveAll(h => db.Entry(h).State == EntityState.Detached);
        var plan = HoldColorProposer.InitialPlan(original.Photo!, holds, ct);
        using var lease = await WallHoldWriteLock.AcquireAsync(wall.Id, ct: ct);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var claimed = await PendingPanels(db).Where(p => p.Id == original.Id && p.PhotoRevision == original.PhotoRevision)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.PendingDetectionRevision, (int?)null), ct);
        if (claimed == 0)
        {
            return null;
        }

        foreach (var hold in holds)
        {
            hold.Generation = wall.CurrentGeneration;
            hold.WallPanelId = original.Id;
            if (string.IsNullOrWhiteSpace(hold.Color) && plan.TryGetValue(hold.Id, out var color)
                && Holds.HoldPalette.IsValidFor(color, hold.Material))
            {
                hold.Color = hold.ProposedColor = color;
            }
        }

        await HoldStacker.StackNewAsync(db, holds, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        lease.Dispose();
        _logger.LogInformation("Initial detection held the write lock for {ElapsedMs} ms on wall {WallId} with {Holds} holds", timer.ElapsedMilliseconds, wall.Id, kept);
        return kept;
    }

    private async Task<(List<Hold> Holds, int Kept)> DetectPhotoAsync(
        BlocwerkDbContext db, Wall wall, byte[] photo, CancellationToken ct, bool initial = false)
    {
        var wallId = wall.Id;
        using var recognitionWall = RecognitionWallScope.Begin(wallId);
        using var recognitionPhoto = RecognitionPhotoScope.Begin(photo);
        var detectedHolds = _holdDetectionService is QueuedHoldDetectionService queued
            ? await queued.DetectHoldsAsync(photo, null, ct)
            : await _holdDetectionService.DetectHoldsAsync(photo).WaitAsync(ct);
        var newHolds = detectedHolds.Select(detected => new Hold
        {
            WallId = wallId,
            X = detected.X,
            Y = detected.Y,
            Radius = detected.Radius,
            DetectedBox = HoldDetectedBox.Of(detected),
            Color = detected.Color,
            Confidence = detected.Confidence,
            IsAutoDetected = true,
        }).ToList();
        db.Holds.AddRange(newHolds);
        var enrichment = await holdEnrichment.EnrichSafelyAsync(db, new HoldEnrichmentRequest(photo, wall, newHolds), _logger, ct);
        if (initial && enrichment.Failed)
        {
            throw new UserFacingException("Hold outlining failed. Try again.");
        }

        var kept = newHolds.Count - enrichment.DroppedMarkerHolds.Count;
        return (newHolds, kept);
    }
}
