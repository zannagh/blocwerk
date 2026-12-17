// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Jobs;
using Blocwerk.Core.Pulse;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Blocwerk.Web.State.Live;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The list behind the administration's "Background jobs" page and the wall's compact panel: every job the user may watch
/// (<see cref="IJobProgressService"/>), polled every <see cref="RefreshEvery"/> while the list is on screen
/// (<see cref="ShownPoller"/>). A wall's list re-reads on that wall's job pulses instead (<see cref="PulseWake"/>); the
/// administration's list of every wall keeps polling.
/// </summary>
public partial class JobProgressList : IAsyncDisposable
{
    /// <summary>How often the list refreshes while it is shown.</summary>
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(4);

    private readonly CancellationTokenSource disposed = new();
    private readonly PulseHolder<PulseWake> wake = new();
    private ElementReference root;
    private JobProgressSnapshot? snapshot;
    private string? error;
    private bool showRecent = true;
    private Guid? wakeWallId;

    /// <summary>Only this wall's jobs (null: every wall the user may watch).</summary>
    [Parameter]
    public Guid? WallId { get; set; }

    /// <summary>How far back ended jobs are listed when "include recent" is on.</summary>
    [Parameter]
    public int RecentHours { get; set; } = 24;

    [Inject]
    private IJobProgressService Jobs { get; set; } = default!;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private WallCacheState Cache { get; set; } = default!;

    [Inject]
    private IWallPulse Pulse { get; set; } = default!;

    [Inject]
    private ILogger<JobProgressList> Logger { get; set; } = default!;

    private int RunningCount => snapshot?.Jobs.Count(j => j.State == JobStates.Running) ?? 0;

    public async ValueTask DisposeAsync()
    {
        // Cancelled, not disposed: the refresh loop may still observe its token (a source without timers holds nothing).
        await disposed.CancelAsync();
        wake.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Whether the list keeps its interval although it has pulses: an active capture import (its byte count lives in
    /// memory and pulses nothing), an active batch of recognition jobs or a scan (they pulse nothing either) or an active
    /// runner job, whose runner's online and paused state no pulse carries.
    /// </summary>
    internal static bool PollsOnInterval(JobProgressSnapshot? snapshot) =>
        snapshot?.Jobs.Any(j => JobStates.IsActive(j.State)
            && (j.Kind is JobKinds.Import or JobKinds.HoldDetection or JobKinds.HoldOutline or JobKinds.GpuScan || JobKinds.IsGpu(j.Kind))) == true;

    /// <summary>The line under a job: when it started, when it last moved or ended, and the remaining time.</summary>
    internal static string Meta(JobProgressItem job)
    {
        var parts = new List<string>();
        if (job.Percent is { } percent)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{percent:0.#} %"));
        }

        if (job is { Step: { } step, TotalSteps: { } total })
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"step {step:N0}/{total:N0}"));
        }

        if (job.EtaSeconds is { } eta)
        {
            parts.Add($"about {Duration(eta)} left{(job.EtaSource == JobEtaSources.History ? " (usual time)" : string.Empty)}");
        }

        if (job.StartedAt is { } started)
        {
            parts.Add($"started {Ago(started)}");
        }

        parts.Add(job.EndedAt is { } ended ? $"ended {Ago(ended)}" : job.UpdatedAt is { } updated ? $"updated {Ago(updated)}" : string.Empty);
        if (job.RunnerName is not null)
        {
            parts.Add($"on {job.RunnerName}");
        }

        return string.Join(" · ", parts.Where(p => p.Length > 0));
    }

    /// <summary>A remaining time in words: seconds under a minute, minutes under two hours, hours beyond.</summary>
    internal static string Duration(double seconds) => seconds switch
    {
        < 60 => string.Create(CultureInfo.InvariantCulture, $"{Math.Max(1, (int)Math.Round(seconds))} s"),
        < 7200 => string.Create(CultureInfo.InvariantCulture, $"{(int)Math.Round(seconds / 60)} min"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{seconds / 3600:0.#} h"),
    };

    internal static string KindLabel(string kind) => kind switch
    {
        JobKinds.Capture => "3D capture",
        JobKinds.GpuTraining => "Photo-real training",
        JobKinds.GpuTextures => "Textures on a 3D runner",
        JobKinds.GpuHolds => "Holds found on a 3D runner",
        JobKinds.GpuScan => "iPhone scan processed",
        JobKinds.Finish => "Finishing the view",
        JobKinds.FollowUp => "Follow-up step",
        JobKinds.TextureRerender => "Textures again",
        JobKinds.Resolve => "Model solved again",
        JobKinds.Import => "Capture import",
        JobKinds.HoldSearch => "Hold search",
        JobKinds.HoldDetection => "Finding holds",
        JobKinds.HoldOutline => "Tracing hold outlines",
        _ => kind,
    };

    protected override async Task OnParametersSetAsync()
    {
        if (WallId == wakeWallId)
        {
            return;
        }

        wakeWallId = WallId;
        if (WallId is not { } wallId)
        {
            wake.Close();
            return;
        }

        // The holder drops a wake that lands after the list went or after another wall's open started.
        await wake.OpenAsync(wallId, () => PulseWake.OpenAsync(Cache, Pulse, wallId, [PulseTopics.Capture, PulseTopics.GpuJob, PulseTopics.HoldSearch]));
    }

    protected override void OnAfterRender(bool firstRender)
    {
        if (firstRender)
        {
            // The token is taken once, here: the loop never touches the source again (disposing only cancels it).
            _ = new ShownPoller(JS, () => root, InvokeAsync, LoadAsync, Logger, () => PollsOnInterval(snapshot) ? null : wake.Current).RunAsync(RefreshEvery, disposed.Token);
        }
    }

    private static string Ago(DateTimeOffset at) => Pages.Walls.WallGpuRunnersPanel.Ago(at);

    private async Task ToggleRecentAsync(ChangeEventArgs e)
    {
        showRecent = e.Value is true;
        await LoadAsync(disposed.Token);
    }

    /// <summary>Loads the list; false (with the error shown) when it failed.</summary>
    private async Task<bool> LoadAsync(CancellationToken ct)
    {
        try
        {
            snapshot = await Jobs.ListAsync(WallId, showRecent ? TimeSpan.FromHours(RecentHours) : TimeSpan.Zero, ct);
            error = null;
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return true;
        }
        catch (Exception ex)
        {
            Logger.LogDebug(ex, "Could not list the background jobs (wall {WallId})", WallId);
            error = ex is UnauthorizedAccessException or KioskRestrictedException
                ? "Only admins see background jobs."
                : $"{UserFacingException.GenericMessage} Retrying.";
            return false;
        }
        finally
        {
            StateHasChanged();
        }
    }
}
