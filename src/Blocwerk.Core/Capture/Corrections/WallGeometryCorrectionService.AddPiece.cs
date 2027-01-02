// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry.Corrections;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Corrections;

/// <summary>
/// Adding a piece the scan left out: a correction like the others, saved as a new version derived from the active model,
/// with the surface's segment. What stands against it is asked inside the transaction that saves.
/// </summary>
public sealed partial class WallGeometryCorrectionService
{
    public async Task<string> AddAsync(Guid wallId, string pieceId, Guid shownModelId)
    {
        var (db, userId) = await OpenForAdminAsync(wallId);
        await using (db)
        {
            var (name, captureId) = await SavePieceAsync(db, userId, wallId, pieceId, shownModelId);
            Enqueue(captureId);
            return name;
        }
    }

    private async Task<(string Name, Guid? CaptureId)> SavePieceAsync(
        BlocwerkDbContext db, Guid userId, Guid wallId, string pieceId, Guid shownModelId)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();

        // Two admins, or two taps: the second waits here and then sees the first one's model.
        await WallVersionLock.TakeAsync(db, wallId, CancellationToken.None);
        var model = await ActiveModelAsync(db, wallId);
        if (model is null || model.Id != shownModelId)
        {
            throw new UserFacingException(LeftOutWords.ModelChanged);
        }

        var (json, segment) = await PlanPieceAsync(db, model, pieceId);
        var captureOfModel = await db.WallCaptures.AsNoTracking()
            .Where(c => c.WallId == wallId && c.GeometryModelId == model.Id)
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync();
        var context = new CorrectionContext(db, userId, model, Parse(json)!, captureOfModel);
        await AddSegmentAsync(db, segment);
        var (_, captureId) = await StoreVersionAsync(
            context, json, GeometrySimilarity.Identity, dropped: null, GeometryCorrectionKind.Add, $"{segment.Name} added: part of the wall");
        await transaction.CommitAsync();
        return (segment.Name, captureId);
    }

    /// <summary>The model's document with the piece, and the segment that stands for it on the wall.</summary>
    private static async Task<(string Json, WallSegment Segment)> PlanPieceAsync(BlocwerkDbContext db, WallGeometryModel model, string pieceId)
    {
        var chain = await ScanPieceChain.ReadAsync(db, model)
                    ?? throw new UserFacingException(LeftOutWords.Sentence(LeftOutBlock.UnknownChanges));
        var block = await BlockAsync(db, model.WallId);
        if (block != LeftOutBlock.None)
        {
            throw new UserFacingException(LeftOutWords.Sentence(block));
        }

        var piece = ScanPieces.Offered(model.Json).FirstOrDefault(p => p.Id == pieceId)
                    ?? throw new UserFacingException(LeftOutWords.PieceGone);
        var index = await ScanPieceChain.SurfaceIndexAsync(db, model, pieceId);
        var moved = ScanPieces.Measured(ScanPieces.Moved(piece, chain), model.Json);
        var json = Stamped(ScanPieces.With(model.Json, moved, index), model.Id, pieceId);
        var document = Parse(json) ?? throw new UserFacingException("The model with this piece would not be valid, so nothing was changed.");
        return (json, ScanModelEdits.Segments(model.WallId, document, 0).Single(s => s.MarkerSegmentIndex == index));
    }

    /// <summary>The correction's record. Not <see cref="WallGeometryModelTransformer.Stamp"/>: that re-derives every surface's angles.</summary>
    private static string Stamped(string json, Guid fromModelId, string facetId)
    {
        var root = JsonNode.Parse(json)!.AsObject();
        GeometryJson.Child(root, "quality")["correction"] = new JsonObject
        {
            ["kind"] = nameof(GeometryCorrectionKind.Add).ToLowerInvariant(),
            ["fromModelId"] = fromModelId.ToString(),
            ["similarity"] = CorrectionEdge.ToJson(GeometrySimilarity.Identity),
            ["facet"] = facetId,
            ["at"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
        };
        return root.ToJsonString();
    }

    /// <summary>A piece that was added and dropped again left its segment: it is taken up again.</summary>
    private static async Task AddSegmentAsync(BlocwerkDbContext db, WallSegment segment)
    {
        var segments = await db.WallSegments.Where(s => s.WallId == segment.WallId).ToListAsync();
        if (segments.FirstOrDefault(s => s.MarkerSegmentIndex == segment.MarkerSegmentIndex) is { } old)
        {
            (old.Name, old.Angle, old.Yaw) = (segment.Name, segment.Angle, segment.Yaw);
            return;
        }

        segment.SortOrder = segments.Select(s => s.SortOrder).DefaultIfEmpty(-1).Max() + 1;
        db.WallSegments.Add(segment);
    }
}
