// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.State;

/// <summary>The sets of one open pull-ups page.</summary>
public sealed class PullupSets(ITrainingService training, ILogger logger) : SavedSets<PullupSession, PullupSet>(logger)
{
    /// <summary>The repetitions of each set on this page, the ones not saved yet last.</summary>
    public IEnumerable<long> Repetitions => Amounts;

    /// <summary>The summed repetitions of the earlier sets.</summary>
    public long EarlierRepetitions => EarlierAmount;

    /// <summary>The repetitions of all sets.</summary>
    public long Total => TotalAmount;

    /// <summary>Adds a finished set and saves it, after any that wait already.</summary>
    /// <param name="repetitions">How many.</param>
    /// <param name="additionalWeightKg">The added weight.</param>
    /// <param name="at">When it was finished.</param>
    /// <returns>When it is saved, or could not be.</returns>
    public Task AddAsync(int repetitions, double additionalWeightKg, DateTimeOffset at) => AddAsync(new PullupSet
    {
        Key = Guid.NewGuid(),
        FreshKey = Guid.NewGuid(),
        Repetitions = repetitions,
        AdditionalWeightKg = additionalWeightKg,
        At = at,
    });

    /// <summary>Saves what waits and closes the session with its weight.</summary>
    /// <param name="additionalWeightKg">The added weight.</param>
    /// <returns>How it went.</returns>
    public Task<TrainingFinish> FinishAsync(double additionalWeightKg) =>
        FinishAsync(key => training.SetPullupLoadAsync(key, additionalWeightKg));

    /// <inheritdoc/>
    protected override Task<PullupSession> SendAsync(PullupSet set) => training.AddPullupSetAsync(set);

    /// <inheritdoc/>
    protected override Task DeleteAsync(IReadOnlyCollection<Guid> keys) => training.DiscardPullupSessionsAsync(keys);

    /// <inheritdoc/>
    protected override long AmountOf(PullupSession session) => session.Repetitions;
}
