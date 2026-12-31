// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Allowances;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldStacks;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Recognition.Pull;
using Blocwerk.Core.Recognition.Remote;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    private static readonly Capture.Replay.KeyedAsyncLocks<Guid> CreationLocks = new();

    public Task<Wall> CreateFromFormAsync(Guid key, string name, string? description, int angle, byte[]? photo,
        string? contentType, bool autoDetect, CancellationToken ct, Gyms.GymWallPlacement? gym = null, bool onlyOwnRunners = false) =>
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

            var wall = await CreateCoreAsync(name, description, angle, photo, contentType, ct, key, autoDetect, gym, onlyOwnRunners);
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

        var ownOnly = await OwnRunnersOnlyWalls.AppliesAsync(db, wall.Id, ct);
        using var live = ownOnly ? null : previews?.Begin(wall.Id);
        live?.ReadColoursOnlyWhile(() => !OwnRunnersOnly(wall.Id));
        RecognitionPreviewScope.Open(live);
        var (holds, kept) = await DetectPhotoAsync(db, wall, original.Photo!, ct, initial: true);
        live?.Saving();

        // A hold's place in the list is its number in the preview: read before the marker holds go.
        var questions = holds.Select((hold, number) => (hold, Question: PullQuestion.For(hold, number))).ToList();
        holds.RemoveAll(h => db.Entry(h).State == EntityState.Detached);
        // Asked again before each read: the switch may have been turned on during the detection.
        var plan = OwnRunnersOnly(wall.Id) ? [] : HoldColorProposer.InitialPlan(original.Photo!, holds, ct);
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
        if (_pushNotificationService is not null)
        {
            await _pushNotificationService.NotifyInitialPhotoReadyAsync(wall.Id);
        }

        if (pullProposer is not null && !OwnRunnersOnly(wall.Id))
        {
            var saved = holds.Select(h => h.Id).ToHashSet();
            await pullProposer.RunAsync(
                OpenForOwnerAsync, wall.Id, original.Photo!, [.. questions.Where(q => saved.Contains(q.hold.Id)).Select(q => q.Question).OfType<PullQuestion>()], live, ct);
        }

        live?.Done();
        return kept;

        async Task<BlocwerkDbContext> OpenForOwnerAsync(CancellationToken token)
        {
            var fresh = await _dbContextFactory.CreateDbContextAsync(token);
            fresh.CurrentUserId = wall.OwnerId;
            return fresh;
        }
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
        RecognitionPreviewScope.Current?.Detected(detectedHolds, photo);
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

    public Task<Wall> CreateWallAsync(string name, string? description, int angle = 0) =>
        CreateCoreAsync(name, description, angle, null, null, CancellationToken.None);

    public Task<Wall> CreateGymWallAsync(
        string name, string? description, int angle, Gyms.GymWallPlacement gym, CancellationToken ct = default) =>
        CreateCoreAsync(name, description, angle, null, null, ct, gym: gym);

    // A person's own walls and those in gyms are counted apart, both under the person's lock, which the create holds
    // until it has saved. Null when no limit applies: switched off, or an app admin.
    private async Task<IDbContextTransaction?> HoldWithinWallLimitAsync(BlocwerkDbContext db, Guid userId, bool inGym, CancellationToken ct)
    {
        var cap = inGym ? creationOptions.MaxInGymsPerUser : creationOptions.MaxOwnedPerUser;
        if (cap <= 0 || await AppAdminGuard.IsAppAdminAsync(db, userId, ct))
        {
            return null;
        }

        var held = await LimitLock.HoldPersonAsync(db, userId, ct);
        var full = inGym
            ? await WallAllowanceRules.InGymsAsync(db, userId, ct) >= cap
            : await WallAllowanceRules.OwnedAsync(db, userId, ct) >= await WallAllowanceRules.AllowedAsync(db, userId, cap, ct);
        if (full)
        {
            await held.DisposeAsync();
            throw new UserFacingException(inGym ? GymWallLimitMessage : WallLimitMessage);
        }

        return held;
    }

    private async Task<Wall> CreateCoreAsync(
        string name, string? description, int angle, byte[]? photo, string? contentType, CancellationToken ct, Guid? key = null, bool detect = false,
        Gyms.GymWallPlacement? gym = null, bool onlyOwnRunners = false)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.Create");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync().WaitAsync(ct);
            await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
            db.CurrentUserId = Guid.Empty;

            // A tablet is registered to exactly one wall and can never be registered to a wall
            // created after the fact. Creating one from the kiosk only ever produces a wall the
            // acting user owns and cannot see from here — and it is a write outside the kiosk's wall.
            KioskGuard.EnsureNotKiosk(_kioskContext, db, "Creating a wall");

            await using var held = await HoldWithinWallLimitAsync(db, user.Id, inGym: gym is not null, ct);

            ProhibitedWordList.EnsureAllowed(name, description);
            var wall = new Wall
            {
                Id = key ?? Guid.NewGuid(),
                Name = name,
                Description = description,
                OwnerId = user.Id,
                Angle = angle,
                Photo = photo,
                PhotoContentType = contentType,

                // With the wall, so that its first photo is never read by the server.
                OnlyOwnRunners = onlyOwnRunners,
            };

            if (gym is not null)
            {
                await gym.ApplyAsync(db, wall, publicWalls, ct);
            }

            db.Walls.Add(wall);

            db.WallMembers.Add(new WallMember
            {
                UserId = user.Id,
                WallId = wall.Id,
                Role = WallRole.Admin,
            });

            WallCenterPanelConvergence.EnsureCenterPanel(db, wall, [], []);
            if (detect && photo != null)
            {
                var panel = db.WallPanels.Local.Single(p => p.WallId == wall.Id);
                panel.PendingDetectionRevision = panel.PhotoRevision;
            }

            if (photo != null)
            {
                db.ActivityLog.Add(new ActivityLogEntry { WallId = wall.Id, UserId = user.Id, Type = ActivityType.WallPhotoUploaded });
            }

            await db.SaveChangesAsync(ct);
            if (held is not null)
            {
                await held.CommitAsync(ct);
            }

            BlocwerkMetrics.RecordWallCreated(wall.Id);
            _logger.LogInformation("Wall {WallId} created by {UserId}", wall.Id, user.Id);
            return wall;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    private bool OwnRunnersOnly(Guid wallId)
    {
        using var db = _dbContextFactory.CreateDbContext();
        return OwnRunnersOnlyWalls.In(db).Any(id => id == wallId);
    }
}
