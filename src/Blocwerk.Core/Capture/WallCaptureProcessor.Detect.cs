using Blocwerk.Core.Jobs.Priority;
using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition.Remote;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture;

/// <summary>Stage 1: markers for every photo that has none recorded yet (uploads normally detect already).</summary>
public sealed partial class WallCaptureProcessor
{
    private async Task DetectMarkersAsync(CaptureRun run, CancellationToken ct)
    {
        var captureId = run.Capture.Id;
        var pending = (await LoadPhotosAsync(captureId, ct)).Where(p => p.MarkersJson is null).ToList();
        if (run.Capture.SolveJobId is not null || run.Capture.SfmJobId is not null || pending.Count == 0)
        {
            return;
        }

        using var recognitionWall = RecognitionWallScope.Begin(run.Capture.WallId);
        RecognitionWallScope.AskedBy(JobAsker.Current ?? run.Capture.CreatedByUserId);
        for (var i = 0; i < pending.Count; i++)
        {
            await SetStageAsync(
                captureId, WallCaptureStatus.Detecting, 0.02 + (0.18 * i / pending.Count),
                $"Finding markers in photo {i + 1} of {pending.Count}", ct);
            var bytes = await files.ReadAsync(pending[i].StoredPath, ct)
                        ?? throw new CaptureFailedException($"Photo {pending[i].Index} is missing on the server. Please upload it again.");
            var focalPx = CapturePlanLayoutCheck.FocalPx(pending[i].Focal35mm, pending[i].Width, pending[i].Height);
            var markers = await CaptureMarkerDetection.DetectAsync(markerDetection, bytes, run.Layout, focalPx, ct);
            var markersJson = JsonSerializer.Serialize(markers);
            await using var db = dbContextFactory.CreateDbContext();
            await db.WallCapturePhotos
                .Where(p => p.Id == pending[i].Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.MarkersJson, markersJson), ct);
        }
    }
}
