// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallUndo;

/// <summary>
/// <see cref="IWallUndoService"/>. The version before the update comes back as a NEW version: no hold, photo or boulder is
/// deleted, and the undone version stays in the history.
/// </summary>
public sealed class WallUndoService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    ILogger<WallUndoService> logger,
    IChangeJournal? journal = null,
    IKioskContext? kioskContext = null) : IWallUndoService
{
    /// <summary>The label of the undo's change-journal batch.</summary>
    public const string BatchLabel = "wall-update-undo";

    private const string NothingMessage = "This wall has no update that can be undone.";

    /// <inheritdoc/>
    public async Task<WallUndoPreview?> PreviewAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(wallId, ct);
        if (await WallUndoGuard.FindAsync(db, wallId, ct) is not { } record || await WallUndoGuard.IsFirstContentAsync(db, record, ct))
        {
            return null;
        }

        await WallUndoGuard.EnsureQuietAsync(db, wallId, ct);
        return await DescribeAsync(db, await WallUndoPlanner.PlanAsync(db, record, ct), ct);
    }

    /// <inheritdoc/>
    public async Task UndoAsync(Guid wallId, Guid recordId, string version, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(wallId, ct);
        using var holdWrite = await WallHoldWriteLock.AcquireAsync(wallId, ct: ct);
        await WallUndoGuard.EnsureQuietAsync(db, wallId, ct);
        var record = await WallUndoGuard.FindAsync(db, wallId, ct);
        if (record is null || record.Id != recordId)
        {
            throw new UserFacingException(NothingMessage);
        }

        var plan = await WallUndoPlanner.PlanAsync(db, record, ct);
        if (plan.Version != version)
        {
            throw new UserFacingException(WallUndoGuard.ChangedMessage);
        }

        await SaveAsync(db, plan, ct);
        logger.LogInformation(
            "Update of wall {WallId} undone by {UserId}: version {Undone} back to {From} as {New}, {Kept} boulders kept as history, 3D model {Model}",
            wallId, db.CurrentUserId, record.ToGeneration, record.FromGeneration, plan.NewGeneration, plan.Boulders.Count(b => b.Kept), plan.Model.Kind);
    }

    private async Task SaveAsync(BlocwerkDbContext db, WallUndoPlan plan, CancellationToken ct)
    {
        using var feedScope = FeedScope.Begin(plan.WallId, BatchLabel);
        using var batch = journal?.BeginBatch(BatchLabel, ChangeJournalScopeKind.Wall, plan.WallId);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await WallVersionLock.TakeAsync(db, plan.WallId, ct);
            await WallUndoGuard.EnsureQuietAsync(db, plan.WallId, ct);
            var record = plan.Record;
            record.UndoneAt = DateTimeOffset.UtcNow;
            record.UndoneByUserId = db.CurrentUserId;
            record.UndoneToGeneration = plan.NewGeneration;
            record.UndoSummaryJson = JsonSerializer.Serialize(new
            {
                panels = plan.Cells.Count,
                boulders = plan.Boulders.Count,
                kept = plan.Boulders.Count(b => b.Kept),
                holdsLeft = plan.HoldsLeft.Count,
                holdsBack = plan.HoldsBack.Count,
                linksLost = plan.Links.Lost,
                model = plan.Model.Kind.ToString(),
            });
            await ShowModelAsync(db, plan, ct);
            await EnsureStillAsPlannedAsync(db, plan, ct);
            var wall = await db.Walls.FirstAsync(w => w.Id == plan.WallId, ct);
            await WallUndoWriter.WriteAsync(db, plan, wall, db.CurrentUserId, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            logger.LogWarning(ex, "Undo on wall {WallId} lost against another write", plan.WallId);
            throw new UserFacingException(WallUndoGuard.ChangedMessage, ex);
        }
    }

    /// <summary>A boulder saved between reading and writing is seen here: it would be overwritten otherwise.</summary>
    private static async Task EnsureStillAsPlannedAsync(BlocwerkDbContext db, WallUndoPlan plan, CancellationToken ct)
    {
        var now = await WallStateReader.ReadAsync(db, plan.WallId, plan.Cells.Select(c => c.UndoneId).ToList(), ct);
        if (!plan.Version.StartsWith(WallStateReader.Version(now), StringComparison.Ordinal))
        {
            throw new UserFacingException(WallUndoGuard.ChangedMessage);
        }
    }

    /// <summary>The old model is switched off first: the store allows one active model per wall, checked per statement.</summary>
    private static async Task ShowModelAsync(BlocwerkDbContext db, WallUndoPlan plan, CancellationToken ct)
    {
        if (plan.Model.Kind != WallUndoModelKind.Unchanged)
        {
            foreach (var active in await db.WallGeometryModels.Where(m => m.WallId == plan.WallId && m.IsActive).ToListAsync(ct))
            {
                (active.IsActive, active.RetiredAt) = (false, DateTimeOffset.UtcNow);
            }
        }

        // Also claims the record before anything else is written.
        await db.SaveChangesAsync(ct);
        if (plan.Model is { Kind: WallUndoModelKind.Earlier, ShownModelId: { } id })
        {
            var earlier = await db.WallGeometryModels.FirstAsync(m => m.Id == id, ct);
            earlier.IsActive = true;
            var segments = await db.WallSegments.Where(s => s.WallId == plan.WallId).ToListAsync(ct);
            WallGeometrySummary.ApplyMeasured(WallGeometryDocument.Parse(earlier.Json), segments);
            await db.SaveChangesAsync(ct);
            await ModelFamily.RepointCaptureAsync(db, plan.WallId, id);
        }
        else if (plan.Model.Kind == WallUndoModelKind.Hidden)
        {
            // No model is shown any more: its measured angles go with it, or the wall page and the wall document
            // would keep showing the undone model's.
            WallGeometrySummary.ClearMeasured(await db.WallSegments.Where(s => s.WallId == plan.WallId).ToListAsync(ct));
            await db.SaveChangesAsync(ct);
        }
    }

    private static async Task<WallUndoPreview> DescribeAsync(BlocwerkDbContext db, WallUndoPlan plan, CancellationToken ct)
    {
        var ids = plan.Boulders.Where(b => b.Kept || b.Edited).Select(b => b.State.Id).ToList();
        var names = await db.Boulders.AsNoTracking().Where(b => ids.Contains(b.Id))
            .Select(b => new { b.Id, b.Name, Hide = b.IsDraft && b.CreatedByUserId != db.CurrentUserId })
            .ToDictionaryAsync(b => b.Id, b => b.Hide ? "Someone's unpublished draft" : b.Name, ct);
        List<string> Names(Func<BoulderUndo, bool> which) =>
            plan.Boulders.Where(which).Select(b => names[b.State.Id]).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var cells = plan.Cells.SelectMany(c => new[] { (c.UndoneId, c), (c.OldId, c) }).ToDictionary(x => x.Item1, x => x.c);
        string Place(Hold h) =>
            Lower(h.WallPanelId is { } id && cells.TryGetValue(id, out var c) ? PanelPositionName.Describe(c.Col, c.Row) : PanelPositionName.Describe(0, 0));
        string HoldName(Hold h) => $"{(string.IsNullOrWhiteSpace(h.Name) ? "Unnamed hold" : h.Name)} ({Place(h)})";
        return new WallUndoPreview(
            plan.Record.Id, plan.Record.AppliedAt, plan.Record.AppliedAt + WallUndoGuard.Limit, plan.Version, plan.Cells.Count,
            Names(b => b.Kept), Names(b => b.Edited && !b.Kept), plan.HoldsLeft.Select(HoldName).Order().ToList(),
            plan.HoldsBack.Select(HoldName).Order().ToList(), plan.Links.Lost, plan.Model.Kind);
    }

    /// <summary>The panel's name inside a hold's name: "Hold 2 (right panel)".</summary>
    private static string Lower(string name) => $"{char.ToLowerInvariant(name[0])}{name[1..]}";

    private async Task<BlocwerkDbContext> OpenAsync(Guid wallId, CancellationToken ct)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        var db = await dbContextFactory.CreateDbContextAsync(ct);
        try
        {
            db.CurrentUserId = user.Id;
            KioskGuard.EnsureNotKiosk(kioskContext, db, "Undoing a wall update");
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, ct);
            return db;
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
