// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Runners;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// Turning a received scan into a wall update (<c>docs/scan-processing.md</c>): a wall owner, wall admin or site admin
/// starts it, a job of kind <c>process-scan</c> waits for the wall's own runner. Never from a kiosk. Throws
/// <see cref="ScanUploadException"/> for a refusal and <see cref="UnauthorizedAccessException"/> for a caller who may not.
/// </summary>
public interface IWallScanProcessService
{
    /// <summary>Whether the caller may start processing scans of the wall.</summary>
    Task<bool> MayProcessAsync(Guid wallId, CancellationToken ct);

    /// <summary>What the start dialog shows for the scan.</summary>
    Task<ScanProcessInfo> GetInfoAsync(Guid wallId, Guid scanId, CancellationToken ct);

    /// <summary>Whether a scan computer can process a scan of the wall now (a create scan when the wall has no model).</summary>
    Task<ScanRunnerAvailability> RunnerAvailabilityAsync(Guid wallId, CancellationToken ct);

    /// <summary>
    /// Queues the scan's processing job with the chosen photos (null: the manifest's photos that have a panel); returns the
    /// job's id. Refused (409) unless the scan is received or failed, the wall has an active model and no other update is open.
    /// A failed scan whose job kept a checked result (the import failed, not the run) imports that result again instead,
    /// when the model and the photos are still the job's; its job's id is returned.
    /// </summary>
    Task<Guid> StartAsync(Guid wallId, Guid scanId, IReadOnlyList<ScanPanelPhoto>? photos, CancellationToken ct);

    /// <summary>
    /// As <see cref="StartAsync"/>, with the runner notice for the job it queued (null when nothing was queued or the notice
    /// could not be read: the start itself never fails for it).
    /// </summary>
    Task<ScanStartOutcome> StartWithRunnerAsync(Guid wallId, Guid scanId, IReadOnlyList<ScanPanelPhoto>? photos, CancellationToken ct);

    /// <summary>The path of the scan's current job bundle and the job's id, to run the pipeline by hand.</summary>
    Task<(string Path, Guid JobId)> JobBundleAsync(Guid wallId, Guid scanId, CancellationToken ct);

    /// <summary>
    /// Takes a result zip packed by hand for the scan's current job: checked like a runner's (422 with the reason when
    /// refused), then imported. Refused (409) while a runner holds the job or before processing was started.
    /// </summary>
    Task<ScanImportOutcome> UploadResultAsync(Guid wallId, Guid scanId, Stream body, CancellationToken ct);

    /// <summary>The 3D model the scan proposed as the wall's first; 409 when none waits.</summary>
    Task<ScanModelProposal> GetProposalAsync(Guid wallId, Guid scanId, CancellationToken ct);

    /// <summary>
    /// The same for the web page on which it is confirmed or dropped, with what became of the model when none waits. An
    /// administrator of the installation who does not administer the wall is told only that.
    /// </summary>
    Task<ScanModelCheck> GetModelCheckAsync(Guid wallId, Guid scanId, CancellationToken ct);

    /// <summary>
    /// Confirms the scan's proposed model with the allowed edits (400 for an angle out of range or an unknown unsure piece):
    /// it becomes the wall's active model and the scan's update is prepared from its kept result. 409 when none waits, the
    /// wall got another model meanwhile, another update of the wall is open, or the model waiting is not the one looked at.
    /// </summary>
    Task<ScanImportOutcome> ConfirmProposalAsync(Guid wallId, Guid scanId, ScanModelConfirmation confirmation, CancellationToken ct);

    /// <summary>
    /// Discards the scan's proposed model; the wall stays without one and the scan fails with its result kept. For the same
    /// people as confirming (403 for an administrator of the installation only). 409 when none waits, or not <paramref name="modelId"/>.
    /// </summary>
    Task DiscardProposalAsync(Guid wallId, Guid scanId, Guid? modelId, CancellationToken ct);

    /// <summary>
    /// What starting the wall again would take back; null when it is not offered: no first scan made the wall, it was updated since,
    /// or somebody set a boulder. Anything else in the way comes as <see cref="ScanStartAgain.Stopped"/>.
    /// </summary>
    Task<ScanStartAgain?> GetStartAgainAsync(Guid wallId, CancellationToken ct);

    /// <summary>
    /// Takes back what the first scan gave the wall (model, segments, panels, holds, angle) and nothing else; the scan can be
    /// tried again. 409 with the reason when something that is not the scan's would be lost, or work is under way.
    /// </summary>
    Task StartAgainAsync(Guid wallId, Guid scanId, CancellationToken ct);
}
