// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Training;

/// <summary>
/// The hangboard stopwatch. Each set is saved the moment it is stopped, and the address then names the session, so a
/// deploy, a reload or a closed page loses at most the hang that is running.
/// </summary>
public sealed partial class Hangboard : IDisposable
{
    private int edgeSize = 20;
    private double weight;
    private readonly SemaphoreSlim settling = new(1, 1);
    private bool isRunning;
    private bool finished;
    private bool closing;
    private string? notice;
    private DateTimeOffset startTime;
    private TimeSpan elapsed;
    private Timer? timer;
    private HangboardHold? hold;
    private HangboardSets sets = null!;
    private Guid? addressKey;

    /// <summary>The key of the session to go on with; anything that is not one counts as none.</summary>
    [SupplyParameterFromQuery(Name = "session")]
    public string? Session { get; set; }

    [Inject]
    private ITrainingService TrainingService { get; set; } = null!;

    [Inject]
    private CircuitEditActivity EditActivity { get; set; } = null!;

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    [Inject]
    private ILogger<Hangboard> Logger { get; set; } = null!;

    private string DiscardQuestion => (sets.Saved, sets.Unsaved) switch
    {
        (0, var unsaved) => $"Throw away {Named(unsaved)} not saved yet?",
        (var saved, 0) => $"Delete {saved} saved {(saved == 1 ? "set" : "sets")}?",
        var (saved, unsaved) => $"Delete {saved} saved {(saved == 1 ? "set" : "sets")} and {unsaved} not saved yet?",
    };

    /// <inheritdoc/>
    public void Dispose()
    {
        timer?.Dispose();
        hold?.Dispose();
    }

    /// <inheritdoc/>
    protected override async Task OnInitializedAsync()
    {
        hold = new HangboardHold(EditActivity, JS);
        sets = new HangboardSets(TrainingService, Logger);
        if (Guid.TryParse(Session, out var key) && key != Guid.Empty
            && await TrainingService.FindHangboardSessionToContinueAsync(key, DateTimeOffset.UtcNow) is { } session)
        {
            sets.GoOnWith(session);
            addressKey = key;

            // They hold for the whole session: with the page's own start values the next set would overwrite them.
            edgeSize = session.EdgeSizeMm;
            weight = session.AdditionalWeightKg;
        }
    }

    private static string Named(int count) => count == 1 ? "1 set" : $"{count} sets";

    private static string FormatTimer(TimeSpan ts) =>
        ts.TotalMinutes >= 1 ? $"{(int)ts.TotalMinutes}:{ts.Seconds:D2}.{ts.Milliseconds / 100}" : $"{ts.Seconds}.{ts.Milliseconds / 100}s";

    private static string FormatTotal(double totalSeconds) =>
        totalSeconds >= 60 ? $"{(int)(totalSeconds / 60)}m {(int)(totalSeconds % 60)}s" : $"{totalSeconds:F0}s";

    private Task SyncHoldAsync() => hold!.SyncAsync(unsaved: !finished && (isRunning || sets.Unsaved > 0));

    private async Task StartTimer()
    {
        notice = null;
        startTime = DateTimeOffset.UtcNow;
        elapsed = TimeSpan.Zero;
        isRunning = true;
        timer = new Timer(Tick, null, 0, 100);
        await SyncHoldAsync();
    }

    private void Tick(object? state)
    {
        elapsed = DateTimeOffset.UtcNow - startTime;
        InvokeAsync(StateHasChanged);
    }

    private async Task StopTimer()
    {
        if (!isRunning)
        {
            return; // A second tap that was on its way already.
        }

        var stopped = DateTimeOffset.UtcNow;
        timer?.Dispose();
        timer = null;
        isRunning = false;
        var duration = stopped - startTime; // Not from the clock on the page: a last tick may still come.
        if (duration < HangboardSets.Shortest)
        {
            notice = "Under a second, so it does not count.";
        }
        else
        {
            await sets.AddAsync(duration, edgeSize, weight, stopped);
            if (sets.StartedAnew)
            {
                notice = "This set starts a new session. The earlier ones are under Activity, unless they were deleted.";
            }
        }

        await SettleAsync();
    }

    private async Task FinishSession()
    {
        await CloseAsync(async () =>
        {
            switch (await sets.FinishAsync(edgeSize, weight))
            {
                case HangboardFinish.Done:
                    finished = true;
                    break;
                case HangboardFinish.Gone:
                    notice = "These sets were deleted elsewhere, so there is nothing to finish.";
                    break;
                default:
                    notice = sets.Unsaved == 0 ? "Not finished yet. Please try again." : null;
                    break;
            }
        });
    }

    private async Task DiscardSession()
    {
        await CloseAsync(async () => notice = await sets.DiscardAsync() ? null : "Not discarded. Please try again.");
    }

    private async Task CloseAsync(Func<Task> work)
    {
        if (closing)
        {
            return;
        }

        closing = true;
        try
        {
            await work();
            await SettleAsync();
        }
        finally
        {
            closing = false;
        }
    }

    // The address first: an update that waits for the hold reloads the page the moment it is let go, and the page has to
    // find its session again. One at a time, and what to write is read only then: Finish may be through while the address
    // of the last Stop is still on its way, and that one must not have the last word.
    private async Task SettleAsync()
    {
        await settling.WaitAsync();
        try
        {
            await WriteAddressAsync();
            await SyncHoldAsync();
        }
        finally
        {
            settling.Release();
        }
    }

    private async Task WriteAddressAsync()
    {
        var key = finished ? null : sets.Key;
        if (key != addressKey)
        {
            try
            {
                await using var module = await JS.InvokeAsync<IJSObjectReference>("import", "/js/page-address.js");
                await module.InvokeVoidAsync("setQuery", "/training/hangboard", "session", key?.ToString());
                addressKey = key;
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException or InvalidOperationException)
            {
                // The sets are saved all the same; only a reload would not go on with them.
                Logger.LogDebug(ex, "The hangboard's address could not be set");
            }
        }
    }
}
