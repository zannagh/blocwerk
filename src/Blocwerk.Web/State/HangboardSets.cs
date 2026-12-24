// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.State;

/// <summary>The hangs of one open hangboard page.</summary>
public sealed class HangboardSets(ITrainingService training, ILogger logger) : SavedSets<HangboardSession, HangboardSet>(logger)
{
    /// <summary>A shorter hang is a tap by mistake and does not count.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(1);

    /// <summary>The time of each hang on this page, the ones not saved yet last.</summary>
    public IEnumerable<TimeSpan> Times => Amounts.Select(TimeSpan.FromTicks);

    /// <summary>The summed time of the earlier sets.</summary>
    public TimeSpan EarlierTime => TimeSpan.FromTicks(EarlierAmount);

    /// <summary>The time of all sets.</summary>
    public TimeSpan Total => TimeSpan.FromTicks(TotalAmount);

    /// <summary>Adds a finished hang and saves it, after any that wait already.</summary>
    /// <param name="duration">How long it was.</param>
    /// <param name="edgeSizeMm">The edge.</param>
    /// <param name="additionalWeightKg">The added weight.</param>
    /// <param name="at">When it was stopped.</param>
    /// <returns>When it is saved, or could not be.</returns>
    public Task AddAsync(TimeSpan duration, int edgeSizeMm, double additionalWeightKg, DateTimeOffset at) => AddAsync(new HangboardSet
    {
        Key = Guid.NewGuid(),
        FreshKey = Guid.NewGuid(),
        EdgeSizeMm = edgeSizeMm,
        AdditionalWeightKg = additionalWeightKg,
        Duration = duration,
        At = at,
    });

    /// <summary>Saves what waits and closes the session with its edge and weight.</summary>
    /// <param name="edgeSizeMm">The edge.</param>
    /// <param name="additionalWeightKg">The added weight.</param>
    /// <returns>How it went.</returns>
    public Task<TrainingFinish> FinishAsync(int edgeSizeMm, double additionalWeightKg) =>
        FinishAsync(key => training.SetHangboardLoadAsync(key, edgeSizeMm, additionalWeightKg));

    /// <inheritdoc/>
    protected override Task<HangboardSession> SendAsync(HangboardSet set) => training.AddHangboardSetAsync(set);

    /// <inheritdoc/>
    protected override Task DeleteAsync(IReadOnlyCollection<Guid> keys) => training.DiscardHangboardSessionsAsync(keys);

    /// <inheritdoc/>
    protected override long AmountOf(HangboardSession session) => session.Duration.Ticks;
}
