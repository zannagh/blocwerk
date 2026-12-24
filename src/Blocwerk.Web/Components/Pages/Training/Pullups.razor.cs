// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;

namespace Blocwerk.Web.Components.Pages.Training;

/// <summary>The pull-up counter.</summary>
public sealed partial class Pullups : TrainingSetsPage<PullupSession, PullupSet>
{
    private double weight;
    private int currentReps;
    private PullupSets sets = null!;

    /// <inheritdoc/>
    protected override SavedSets<PullupSession, PullupSet> Saved => sets;

    /// <inheritdoc/>
    protected override string Path => "/training/pullups";

    /// <inheritdoc/>
    protected override async Task OnInitializedAsync()
    {
        sets = new PullupSets(TrainingService, Loggers.CreateLogger<PullupSets>());
        if (await GoOnAsync(TrainingService.FindPullupSessionToContinueAsync) is { } session)
        {
            weight = session.AdditionalWeightKg;
        }
    }

    private void AddRep()
    {
        Notice = null;
        currentReps++;
    }

    private void UndoRep()
    {
        if (currentReps > 0)
        {
            currentReps--;
        }
    }

    private async Task FinishSet()
    {
        if (currentReps == 0)
        {
            return;
        }

        var repetitions = currentReps;
        currentReps = 0;
        await sets.AddAsync(repetitions, weight, DateTimeOffset.UtcNow);
        await SetAddedAsync();
    }

    private Task FinishSession() => FinishAsync(() => sets.FinishAsync(weight));
}
