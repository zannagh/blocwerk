using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture;

/// <summary>Validating a draft and handing it to the pipeline, always as a markerless (photo features) capture.</summary>
public sealed partial class WallCaptureService
{
    public async Task<IReadOnlyList<string>> StartAsync(
        Guid captureId,
        string? notes,
        SplatQuality splatQuality = SplatQuality.High)
    {
        if (!IsComputeConfigured)
        {
            return ["The 3D computation service is not configured on this server. Import a wall-geometry.json instead."];
        }

        var (db, userId, capture) = await OpenDraftAsync(captureId);
        await using (db)
        {
            var errors = await StartProblemsAsync(db, capture, await IsMarkerlessAvailableAsync());
            if (errors.Count > 0)
            {
                return errors;
            }

            if (await FitProblemAsync(db, capture.Id, IsSplatConfigured ? CaptureFit.Start : CaptureFit.Geometry) is { } tooBig)
            {
                return [tooBig];
            }

            capture.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()[..Math.Min(notes.Trim().Length, 2048)];
            capture.SplatQuality = splatQuality;

            capture.GeometryMode = WallCaptureGeometryMode.Features;
            capture.Status = WallCaptureStatus.Queued;
            capture.Stage = "Waiting to start";
            capture.Progress = 0;
            capture.CreatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            queue.Enqueue(capture.Id, userId);
            logger.LogInformation("Capture {CaptureId} of wall {WallId} started by {UserId}", capture.Id, capture.WallId, userId);
            return [];
        }
    }

    private static async Task<List<string>> StartProblemsAsync(BlocwerkDbContext db, WallCapture capture, bool markerless)
    {
        var errors = new List<string>();
        if (await OwnRunnersOnlyWalls.AppliesAsync(db, capture.WallId))
        {
            errors.Add(OwnRunnersOnlyException.NoCapture);
            return errors;
        }

        if (await db.WallCapturePhotos.CountAsync(p => p.CaptureId == capture.Id) < 2)
        {
            errors.Add("Upload at least two photos of the wall.");
        }

        if (!markerless)
        {
            errors.Add("Measuring the wall from photo features is not available on this server.");
        }

        var running = await db.WallCaptures.AnyAsync(c => c.WallId == capture.WallId && c.Id != capture.Id
            && (c.Status == WallCaptureStatus.Queued || c.Status == WallCaptureStatus.Detecting
                || c.Status == WallCaptureStatus.Solving || c.Status == WallCaptureStatus.Texturing));
        if (running)
        {
            errors.Add("Another capture of this wall is still being processed. Wait for it to finish.");
        }

        if (await CaptureRedoMarks.Redoing(db.WallCaptures.Where(c => c.WallId == capture.WallId && c.Id != capture.Id)).AnyAsync())
        {
            errors.Add(CaptureRedoMarks.BusyMessage + " Wait for it to finish.");
        }

        return errors;
    }
}
