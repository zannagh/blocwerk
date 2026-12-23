// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Refresh;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>What the page for a scan's proposed 3D model shows, also when the model is no longer there to be checked.</summary>
public sealed partial class WallScanProcessService
{
    public async Task<ScanModelCheck> GetModelCheckAsync(Guid wallId, Guid scanId, CancellationToken ct)
    {
        await using var db = await OpenForAdminAsync(wallId, ct);
        if (await ConfirmBlockedAsync(db, wallId, ct) is not null)
        {
            return new ScanModelCheck(ScanModelCheckState.NotWallAdmin);
        }

        var wall = await db.Walls.AsNoTracking().Where(w => w.Id == wallId).Select(w => new { w.Name, w.Angle }).FirstAsync(ct);
        var scan = await db.WallCaptures.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == scanId && c.WallId == wallId && c.GeometryMode == WallCaptureGeometryMode.Device, ct);
        var state = scan is null || !ScanStates.IsReceived(scan.Status) ? ScanModelCheckState.Gone : await ModelStateAsync(db, scan, ct);
        var check = new ScanModelCheck(state, wall.Name, wall.Angle);
        if (state != ScanModelCheckState.Waits)
        {
            return check;
        }

        // One answer for "it waits" and the model itself: the scan may change between two looks.
        try
        {
            var (_, job, model) = await ProposalAsync(db, wallId, scanId, ct);
            return check with
            {
                State = await db.WallGeometryModels.AnyAsync(m => m.WallId == wallId && m.IsActive, ct) ? ScanModelCheckState.WallHasOther : state,
                FirstContent = await WallFirstSetup.IsFirstSetupAsync(db, wallId),
                OpenUpdate = await HasOpenUpdateAsync(db, wallId, ct),
                Doubts = ScanModelClarity.ReasonsToAsk(new ScanCreatedModel(model.Json, WallGeometryDocument.Parse(model.Json))),
                Proposal = ScanModelProposal.From(scanId, job.Id, model.Id, model.Json),
            };
        }
        catch (ScanUploadException)
        {
            return check with { State = ScanModelCheckState.None };
        }
    }

    private static async Task<ScanModelCheckState> ModelStateAsync(BlocwerkDbContext db, WallCapture scan, CancellationToken ct) => scan.Status switch
    {
        WallCaptureStatus.ModelProposed => ScanModelCheckState.Waits,
        WallCaptureStatus.Importing or WallCaptureStatus.Imported => ScanModelCheckState.Confirmed,
        WallCaptureStatus.ProcessingQueued or WallCaptureStatus.Processing => ScanModelCheckState.Processing,
        WallCaptureStatus.ProcessingFailed when scan.Error == DiscardedReason => ScanModelCheckState.Dropped,
        WallCaptureStatus.ProcessingFailed when await IsActiveAsync(db, scan, ct) => ScanModelCheckState.ImportFailed,
        _ => ScanModelCheckState.None,
    };

    /// <summary>The model this scan made was confirmed: it is the wall's active one.</summary>
    private static async Task<bool> IsActiveAsync(BlocwerkDbContext db, WallCapture scan, CancellationToken ct)
    {
        var source = await LatestJobAsync(db, scan.Id, ct) is { } job ? ScanResultImporter.ProposalSource(job.Id) : null;
        return source is not null && await db.WallGeometryModels.AnyAsync(m => m.WallId == scan.WallId && m.IsActive && m.Source == source, ct);
    }
}
