// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>
/// One finished set, to be added to the session it belongs to. Sent again unchanged after a lost answer, it is not
/// counted twice.
/// </summary>
/// <typeparam name="TSession">The kind of session.</typeparam>
public abstract record TrainingSet<TSession>
    where TSession : class, ITrainingSession, new()
{
    /// <summary>The key of the session it belongs to; its first set creates the session under it.</summary>
    public required Guid Key { get; init; }

    /// <summary>The key of a new session, for when the one of <see cref="Key"/> is gone or from another training.</summary>
    public required Guid FreshKey { get; init; }

    /// <summary>The added weight, which holds for the whole session: the last one wins.</summary>
    public required double AdditionalWeightKg { get; init; }

    /// <summary>When it was finished.</summary>
    public required DateTimeOffset At { get; init; }

    /// <summary>How many sets the session had when this one was first sent, as far as the sender knew.</summary>
    public int SetsBefore { get; init; }

    /// <summary>The summed <see cref="Amount"/> the session had then.</summary>
    public long AmountBefore { get; init; }

    /// <summary>Whether it is sent again after a try whose answer never came.</summary>
    public bool SentBefore { get; init; }

    /// <summary>What the set adds to the session: ticks of a hang, or repetitions.</summary>
    public abstract long Amount { get; }

    /// <summary>
    /// Whether it may be in the session already, which its sum then tells. Another tab's set of the same amount looks the
    /// same, so where equal amounts are common this is only asked for a set sent again.
    /// </summary>
    protected virtual bool MayBeIn => SentBefore;

    /// <summary>The summed amount of a session.</summary>
    /// <param name="session">The session.</param>
    /// <returns>In the unit of <see cref="Amount"/>.</returns>
    public abstract long AmountOf(TSession session);

    /// <summary>Adds the set's amount, and writes what holds for the whole session.</summary>
    /// <param name="session">The session.</param>
    internal virtual void AddTo(TSession session)
    {
        session.Sets++;
        session.AdditionalWeightKg = AdditionalWeightKg;
    }

    /// <summary>Whether this very set is in the session already and only the answer was lost.</summary>
    /// <param name="session">The session.</param>
    /// <param name="setsBefore">Its sets without this one.</param>
    /// <param name="amountBefore">Its amount without this one.</param>
    /// <returns>True when nothing is to be added.</returns>
    internal bool IsIn(TSession session, int setsBefore, long amountBefore) =>
        MayBeIn && session.Sets == setsBefore + 1 && AmountOf(session) == amountBefore + Amount;
}
