// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Jobs;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// Opens the wall's "Background jobs" list by itself while photo or scan work runs, so a new wall's admin sees the progress
/// without looking for it. The list only loads once it is shown, so the page asks the jobs service itself: at load and when
/// the wall itself changes (an upload or capture changes the wall; a boulder change is not asked about). It opens once per
/// wall, never closes the list again, and a failed check only leaves the list closed.
/// </summary>
public partial class WallDetail
{
    private bool _jobsOpen;

    [Inject]
    private IJobProgressService JobProgress { get; set; } = default!;

    /// <summary>Whether the job is photo or scan work a new wall's admin waits for.</summary>
    internal static bool IsPhotoWork(JobProgressItem job) =>
        JobStates.IsActive(job.State) && job.Kind is JobKinds.HoldDetection or JobKinds.HoldOutline or JobKinds.GpuScan;

    private async Task OpenJobListForPhotoWorkAsync()
    {
        if (_jobsOpen || !_isAdmin || KioskContext.IsKiosk || !string.IsNullOrEmpty(ShareToken))
        {
            return;
        }

        try
        {
            // The wall may change while the answer is on its way: a late answer is not the new wall's.
            var wallId = WallId;
            var running = await JobProgress.ListAsync(wallId, TimeSpan.Zero, default);
            if (WallId != wallId)
            {
                // Neither opens nor closes the list the new wall may already have opened.
                return;
            }

            _jobsOpen = running.Jobs.Any(IsPhotoWork);
        }
        catch (Exception ex)
        {
            // Never break a render or the refresh over a convenience: the list just stays closed.
            Logger.LogWarning(ex, "Could not check wall {WallId} for photo work to show", WallId);
        }
    }
}
