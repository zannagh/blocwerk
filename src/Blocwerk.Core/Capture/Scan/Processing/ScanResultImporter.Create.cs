// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// A create job's result on a wall that still has no model: the model it made is checked (<see cref="ScanCreatedModel"/>)
/// and stored as the wall's proposed model, inactive, and the scan waits for a person to confirm it
/// (<see cref="WallCaptureStatus.ModelProposed"/>). The result stays with the job: once confirmed, it is imported as the
/// update of the now active model.
/// </summary>
public sealed partial class ScanResultImporter
{
    /// <summary>Why a create job's result is not taken once the wall has another model.</summary>
    public const string GotAModelRefusal = "The wall got a 3D model since processing started; process the scan again to update it.";

    /// <summary>The <see cref="WallGeometryModel.Source"/> of the model scan job <paramref name="jobId"/> proposed.</summary>
    public static string ProposalSource(Guid jobId) => $"scan job {jobId}";

    /// <summary>No other scan's proposed model waits on the wall: then this result is proposed (true).</summary>
    private static async Task<bool> EnsureNoOtherProposalAsync(BlocwerkDbContext db, GpuJob job, CancellationToken ct)
    {
        if (await db.WallCaptures.IgnoreQueryFilters().AnyAsync(
                c => c.WallId == job.WallId && c.Id != job.CaptureId && c.Status == WallCaptureStatus.ModelProposed, ct))
        {
            throw new UserFacingException(WallScanProcessService.ProposalWaitsRefusal);
        }

        return true;
    }

    /// <summary>Stores the model in the unpacked <paramref name="folder"/> as the wall's proposed model (replacing this job's earlier one).</summary>
    private static async Task ProposeAsync(BlocwerkDbContext db, GpuJob job, string folder, Guid requestedBy, CancellationToken ct)
    {
        var made = ScanCreatedModel.Read(folder);
        var source = ProposalSource(job.Id);
        db.WallGeometryModels.RemoveRange(await db.WallGeometryModels.IgnoreQueryFilters()
            .Where(m => m.WallId == job.WallId && m.Source == source && !m.IsActive).ToListAsync(ct));
        var (width, height) = ScanModelEdits.Size(made.Document.Segments.SelectMany(s => s.Facets).Select(ScanModelEdits.Front));
        db.WallGeometryModels.Add(new WallGeometryModel
        {
            WallId = job.WallId,
            Json = made.Json,
            SchemaVersion = made.Document.Version,
            Source = source,
            CreatedByUserId = requestedBy,
            IsActive = false,
            FrameSource = WallGeometryFrameSource.Features,
            WidthMm = width > 0 ? width : null,
            HeightMm = height > 0 ? height : null,
            Notes = $"Made from scan {job.CaptureId}; proposed as the wall's first model.",
        });
        await db.SaveChangesAsync(ct);
    }

    private async Task<ScanImportOutcome> ProposedAsync(BlocwerkDbContext db, WallCapture capture, GpuJob job)
    {
        capture.Status = WallCaptureStatus.ModelProposed;
        capture.Stage = ProposedStage;
        job.Error = null;
        await db.SaveChangesAsync(CancellationToken.None);
        logger.LogInformation("Scan {ScanId}: job {JobId} proposed the wall's first 3D model", capture.Id, job.Id);
        return new ScanImportOutcome(capture.Id, job.Id, capture.Status, capture.Stage, null);
    }
}
