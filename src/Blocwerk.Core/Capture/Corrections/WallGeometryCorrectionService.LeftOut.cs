// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Corrections;

/// <summary>The pieces a scan left out: what can still be added to the wall.</summary>
public sealed partial class WallGeometryCorrectionService : IWallLeftOutService
{
    public async Task<int> CountAsync(Guid wallId)
    {
        var (db, _) = await OpenForAdminAsync(wallId);
        await using (db)
        {
            var model = await ActiveModelAsync(db, wallId);
            return model is null ? 0 : ScanPieces.Offered(model.Json).Count;
        }
    }

    public async Task<WallLeftOut?> GetAsync(Guid wallId)
    {
        var (db, _) = await OpenForAdminAsync(wallId);
        await using (db)
        {
            if (await ActiveModelAsync(db, wallId) is not { } model || Parse(model.Json) is not { } document)
            {
                return null;
            }

            var name = await db.Walls.Where(w => w.Id == wallId).Select(w => w.Name).FirstAsync();
            var chain = await ScanPieceChain.ReadAsync(db, model);
            var newName = $"Surface {ScanPieces.NextIndex(model.Json)}";
            var pieces = ScanPieces.Offered(model.Json)
                .Select(p => chain is null ? p : ScanPieces.Measured(ScanPieces.Moved(p, chain), model.Json))
                .Select(p => new LeftOutPiece(p.Number, View(p, newName), newName))
                .ToList();
            var surfaces = document.Segments
                .SelectMany(s => s.Facets.Select(f => ScanModelProposal.Facet(f, s.Name ?? $"Surface {s.Index}", null, null)))
                .ToList();
            var block = chain is null ? LeftOutBlock.UnknownChanges : await BlockAsync(db, wallId);
            return new WallLeftOut(name, model.Id, surfaces, pieces, block);
        }
    }

    private static Task<WallGeometryModel?> ActiveModelAsync(BlocwerkDbContext db, Guid wallId) =>
        db.WallGeometryModels.AsNoTracking().FirstOrDefaultAsync(m => m.WallId == wallId && m.IsActive);

    private static async Task<LeftOutBlock> BlockAsync(BlocwerkDbContext db, Guid wallId)
    {
        if (await WallUpdateSessions.FindOpenAsync(db, wallId) is not null
            || await db.WallRefreshes.AnyAsync(r => r.WallId == wallId && r.Status <= WallRefreshStatus.Applying))
        {
            return LeftOutBlock.Update;
        }

        var captures = db.WallCaptures.Where(c => c.WallId == wallId);
        var running = await captures.AnyAsync(c => c.Status == WallCaptureStatus.Queued || c.Status == WallCaptureStatus.Detecting
            || c.Status == WallCaptureStatus.Solving || c.Status == WallCaptureStatus.Texturing || c.Status == WallCaptureStatus.Splatting
            || c.Status == WallCaptureStatus.ProcessingQueued || c.Status == WallCaptureStatus.Processing || c.Status == WallCaptureStatus.Importing);
        return running || await CaptureRedoMarks.Redoing(captures).AnyAsync() ? LeftOutBlock.Processing : LeftOutBlock.None;
    }

    private static ScanProposalFacet View(ScanPiece piece, string newName) =>
        ScanModelProposal.Facet(
            piece.Facet.Deserialize<WallGeometryFacet>(ScanModelProposal.JsonOptions)!, newName, piece.Reason, piece.AreaM2);
}
