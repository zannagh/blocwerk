// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Training;

/// <summary>The hangboard stopwatch.</summary>
public sealed partial class Hangboard : TrainingSetsPage<HangboardSession, HangboardSet>, IDisposable
{
    private int edgeSize = 20;
    private double weight;
    private bool isRunning;
    private DateTimeOffset startTime;
    private TimeSpan elapsed;
    private Timer? timer;
    private HangboardHold? hold;
    private HangboardSets sets = null!;

    /// <inheritdoc/>
    protected override SavedSets<HangboardSession, HangboardSet> Saved => sets;

    /// <inheritdoc/>
    protected override string Path => "/training/hangboard";

    [Inject]
    private CircuitEditActivity EditActivity { get; set; } = null!;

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
        sets = new HangboardSets(TrainingService, Loggers.CreateLogger<HangboardSets>());
        if (await GoOnAsync(TrainingService.FindHangboardSessionToContinueAsync) is { } session)
        {
            // They hold for the whole session: with the page's own start values the next set would overwrite them.
            edgeSize = session.EdgeSizeMm;
            weight = session.AdditionalWeightKg;
        }
    }

    /// <inheritdoc/>
    protected override Task SyncHoldAsync() => hold!.SyncAsync(unsaved: !Finished && (isRunning || sets.Unsaved > 0));

    private static string FormatTimer(TimeSpan ts) =>
        ts.TotalMinutes >= 1 ? $"{(int)ts.TotalMinutes}:{ts.Seconds:D2}.{ts.Milliseconds / 100}" : $"{ts.Seconds}.{ts.Milliseconds / 100}s";

    private static string FormatTotal(double totalSeconds) =>
        totalSeconds >= 60 ? $"{(int)(totalSeconds / 60)}m {(int)(totalSeconds % 60)}s" : $"{totalSeconds:F0}s";

    private async Task StartTimer()
    {
        Notice = null;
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
            Notice = "Under a second, so it does not count.";
            await SettleAsync();
            return;
        }

        await sets.AddAsync(duration, edgeSize, weight, stopped);
        await SetAddedAsync();
    }

    private Task FinishSession() => FinishAsync(() => sets.FinishAsync(edgeSize, weight));
}
