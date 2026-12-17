// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Jobs;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// Opens the wall's "Background jobs" list by itself while photo or scan work runs, so a new wall's admin sees the progress
/// without looking for it. The list only loads once it is shown, so the page asks the jobs service itself: at load and on the
/// capture and upload pulses (a cache change). It opens once and never closes the list again.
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
            var running = await JobProgress.ListAsync(WallId, TimeSpan.Zero, default);
            _jobsOpen = running.Jobs.Any(IsPhotoWork);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            // Not a wall this user may watch: the list stays closed.
        }
    }
}
