using Blocwerk.Core.Compute;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture;

public sealed partial class WallCaptureProcessor
{
    /// <summary>The <see cref="WallGeometryModel.Source"/> of the model a capture imported.</summary>
    internal static string ModelSource(Guid captureId) => $"capture {captureId:N}";

    private async Task<(Guid Id, bool IsActive)?> ImportedModelAsync(WallCapture capture, CancellationToken ct)
    {
        var source = ModelSource(capture.Id);
        await using var db = dbContextFactory.CreateDbContext();
        var model = await db.WallGeometryModels
            .Where(m => m.WallId == capture.WallId && m.Source == source)
            .Select(m => new { m.Id, m.IsActive })
            .FirstOrDefaultAsync(ct);
        return model is null ? null : (model.Id, model.IsActive);
    }

    /// <summary>
    /// Submits (unless a job id is already recorded), persists the id at once, and polls to a
    /// terminal state. The id is saved even when a shutdown arrives meanwhile: the job runs on the worker either way,
    /// and a resume without its id would submit a second one. A recorded job the worker no longer knows — it restarted, or the result
    /// expired while the app was down — is submitted again, once.
    /// </summary>
    private async Task<ComputeJobStatus> RunJobAsync(
        string? existingJobId,
        Func<Task<string>> submit,
        Func<string, CancellationToken, Task> persistJobId,
        IComputeJobClient client,
        JobStage stage,
        CancellationToken ct)
    {
        var resubmitted = false;
        var jobId = existingJobId;
        while (true)
        {
            if (jobId is null)
            {
                if (!stage.Silent)
                {
                    await SetStageAsync(stage.CaptureId, stage.Status, stage.From, $"{stage.Label}: sending", ct);
                }

                jobId = await submit();
                await persistJobId(jobId, CancellationToken.None);
            }

            try
            {
                return await PollAsync(client, jobId, stage, ct) with { JobId = jobId };
            }
            catch (ComputeJobException ex) when (ex.Kind == ComputeFailureKind.JobNotFound && !resubmitted)
            {
                logger.LogInformation("Compute job {JobId} is gone; submitting capture {CaptureId} again", jobId, stage.CaptureId);
                resubmitted = true;
                jobId = null;
            }
        }
    }
}
