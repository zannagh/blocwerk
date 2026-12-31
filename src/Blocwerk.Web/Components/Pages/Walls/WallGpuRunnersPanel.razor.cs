// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Pulse;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Blocwerk.Web.State.Live;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The wall's "3D runners" card: runners that can serve it (its own and shared ones) with their
/// online state and current job, the wall's waiting photo-real jobs, and creating a runner (whose
/// key and run commands are shown exactly once). Refreshes on the wall's runner-job pulses, and every
/// <see cref="RunnerStateEvery"/> for what no pulse carries (a runner going on or offline).
/// </summary>
public partial class WallGpuRunnersPanel : IAsyncDisposable
{
    // Whether the wall only uses its own runners, as the switch on this panel says.
    private bool ownOnly;

    /// <summary>The old cadence, kept for what no pulse carries: a runner going online, offline or paused.</summary>
    internal static readonly TimeSpan RunnerStateEvery = TimeSpan.FromSeconds(5);

    private readonly PulseHolder<PulseLoop> pulses = new();
    private IReadOnlyList<GpuRunnerInfo>? runners;
    private IReadOnlyList<GpuJobInfo>? jobs;
    private GpuRunnerCreated? created;
    private string name = string.Empty;
    private string? error;
    private string copyLabel = "Copy key";
    private bool busy;

    [Parameter]
    [EditorRequired]
    public Guid WallId { get; set; }

    [Inject]
    private IGpuRunnerService Runners { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private ILogger<WallGpuRunnersPanel> Logger { get; set; } = default!;

    [Inject]
    private WallCacheState Cache { get; set; } = default!;

    [Inject]
    private IWallPulse Pulse { get; set; } = default!;

    public ValueTask DisposeAsync()
    {
        pulses.Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    internal static string Ago(DateTimeOffset? at)
    {
        if (at is null)
        {
            return "never";
        }

        var age = DateTimeOffset.UtcNow - at.Value;
        return age.TotalSeconds < 60 ? "just now"
            : age.TotalMinutes < 60 ? $"{(int)age.TotalMinutes} min ago"
            : age.TotalHours < 48 ? $"{(int)age.TotalHours} h ago"
            : $"{(int)age.TotalDays} days ago";
    }

    protected override Task OnParametersSetAsync()
    {
        if (!pulses.IsFor(WallId))
        {
            pulses.Open(WallId, () => PulseLoop.Start(
                Cache, Pulse, WallId, [PulseTopics.GpuJob], () => true, InvokeAsync, ReloadAndRenderAsync, Logger, safety: RunnerStateEvery));
        }

        return ReloadAsync();
    }

    private string ServerUrl => Navigation.BaseUri.TrimEnd('/');

    private string CudaCommand => GpuRunnerCommands.Cuda(ServerUrl);

    private string VulkanCommand => GpuRunnerCommands.Vulkan(ServerUrl);

    private string NativeCommand => GpuRunnerCommands.Native(ServerUrl);

    private static string EnvLine(string key) => GpuRunnerCommands.EnvLine(key);

    private static string JobLabel(GpuJobInfo job) => job.Status switch
    {
        "Queued" => $"Waiting: {job.Stage ?? "for a 3D runner"}",
        "Succeeded" => job.Kind == "textures" ? "Rendered; installing on the server" : "Trained; finishing on the server",
        _ => $"On runner “{job.RunnerName}”: {job.Stage} ({job.Progress:P0})",
    };

    private async Task ReloadAndRenderAsync()
    {
        await ReloadAsync();
        StateHasChanged();
    }

    private async Task ReloadAsync()
    {
        try
        {
            runners = await Runners.ListForWallAsync(WallId);
            jobs = await Runners.ListJobsForWallAsync(WallId);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or UserFacingException or KioskRestrictedException or InvalidOperationException)
        {
            Logger.LogDebug(ex, "Could not load the 3D runners of wall {WallId}", WallId);
            error = ex is UnauthorizedAccessException ? "Only wall admins manage 3D runners." : ex.Message;
        }
    }

    private async Task CreateAsync()
    {
        busy = true;
        error = null;
        try
        {
            created = await Runners.CreateAsync(WallId, name);
            name = string.Empty;
            copyLabel = "Copy key";
            await ReloadAsync();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or UserFacingException or KioskRestrictedException)
        {
            error = ex.Message;
        }
        finally
        {
            busy = false;
        }
    }

    private void Dismiss() => created = null;

    private void ShowError(string message) => error = message;

    private async Task CopyAsync(string text)
    {
        try
        {
            await JS.InvokeVoidAsync("navigator.clipboard.writeText", text);
            copyLabel = "Copied";
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException)
        {
            copyLabel = "Copy failed - select the text and copy it manually";
        }
    }
}
