// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// A new wall's first scan with a clear model goes on without a person: the model becomes the wall's active one and the
/// import goes on in the same run, under the same lock. Anything unclear, and any wall that is not new, is asked about.
/// </summary>
public sealed partial class ScanResultImporter
{
    /// <summary>The model's note when nobody confirmed it; the wall's page knows such a model by it.</summary>
    public const string ByItselfNote = "taken over by itself, nothing was unsure";

    /// <summary>The <see cref="WallGeometryModel.Source"/> of a scan's model after its wall was started again: no later proposal of the job is taken for it.</summary>
    public static string StartedAgainSource(string source) => $"{source} (started again)";

    /// <summary>
    /// Makes the scan's model the wall's own when nothing about it or the wall is unclear; answers why a person has to be
    /// asked instead, or nothing when it went on. A context of its own: what a refused activation has changed is never saved.
    /// </summary>
    private async Task<IReadOnlyList<ScanAskReason>> GoOnByItselfAsync(GpuJob job, ScanJobDocument document, ScanCreatedModel made, bool wasProposed, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        db.CurrentUserId = document.RequestedBy;
        await EnsureStillValidAsync(db, job, document, ct); // Again: unpacking takes a while.
        var asks = ScanModelClarity.ReasonsToAsk(made).ToList();
        asks.AddRange(await StopsAsync(db, job, document.RequestedBy, wasProposed, ct));
        if (asks.Count > 0)
        {
            return asks;
        }

        db.WallGeometryModels.RemoveRange(await EarlierProposalsAsync(db, job, ct));
        var model = NewModel(job, made, document.RequestedBy, ByItselfNote);
        try
        {
            await ScanModelActivation.ActivateAsync(
                db, model, made.Json, made.Document, null, (before, after, segments) => jobFiles.RecordForStartingAgain(job.CaptureId, job.Id, before, after, segments), ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Scan {ScanId}: what starting again needs could not be kept, so a person is asked", job.CaptureId);
            return [ScanAskReason.NotRecorded];
        }

        logger.LogInformation("Scan {ScanId}: the 3D model of job {JobId} was clear and is the wall's own now, nobody was asked", job.CaptureId, job.Id);
        return [];
    }

    /// <summary>What about the wall or the scan's past needs a person, although the model may be clear.</summary>
    private async Task<List<ScanAskReason>> StopsAsync(BlocwerkDbContext db, GpuJob job, Guid startedBy, bool wasProposed, CancellationToken ct)
    {
        var stops = new List<ScanAskReason>();
        if (!await WallAdminGuard.IsWallAdminAsync(db, job.WallId, startedBy, ct))
        {
            stops.Add(ScanAskReason.NotWallAdmin);
        }

        var jobs = await ScanJobIdsAsync(db, job, ct);
        if (wasProposed || jobs.Any(id => jobFiles.AskedBecause(job.CaptureId, id) is not null || jobFiles.ProposalNotified(job.CaptureId, id)))
        {
            stops.Add(ScanAskReason.AskedBefore);
        }

        var takenBack = jobs.Select(id => StartedAgainSource(ProposalSource(id))).ToList();
        if (await db.WallGeometryModels.IgnoreQueryFilters().AnyAsync(m => m.WallId == job.WallId && takenBack.Contains(m.Source), ct))
        {
            stops.Add(ScanAskReason.StartedAgain);
        }

        if (await WallScanProcessService.HasOpenUpdateAsync(db, job.WallId, ct))
        {
            stops.Add(ScanAskReason.OpenUpdate);
        }

        if (!await WallFirstSetup.IsFirstSetupAsync(db, job.WallId) || await db.WallSegments.IgnoreQueryFilters().AnyAsync(s => s.WallId == job.WallId, ct))
        {
            stops.Add(ScanAskReason.ContentOnWall);
        }

        return stops;
    }

    private static ScanAskKind KindOf(IReadOnlyCollection<ScanAskReason> asks) =>
        asks.Contains(ScanAskReason.UnsurePieces) ? ScanAskKind.Choose
        : asks.Any(a => a <= ScanAskReason.Angle) ? ScanAskKind.Check
        : ScanAskKind.Confirm;
}
