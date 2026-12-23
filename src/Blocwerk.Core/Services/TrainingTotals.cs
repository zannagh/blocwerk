// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>
/// A session as its only writer has it so far, all sets together. Saved again unchanged it changes nothing, so a client
/// may send it after every set and as often as it likes.
/// </summary>
/// <typeparam name="TSession">The kind of session.</typeparam>
public abstract record TrainingTotals<TSession>
    where TSession : class, ITrainingSession, new()
{
    /// <summary>The session's key.</summary>
    public required Guid Key { get; init; }

    /// <summary>Counts up with every change of the session, from 1: a state that arrives late never replaces a newer one.</summary>
    public required int Revision { get; init; }

    /// <summary>How many sets.</summary>
    public required int Sets { get; init; }

    /// <summary>The added weight of the whole session.</summary>
    public required double AdditionalWeightKg { get; init; }

    /// <summary>When its first set was finished.</summary>
    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>When its last set was finished.</summary>
    public required DateTimeOffset LastSetAt { get; init; }

    /// <summary>Writes the totals over what the session has.</summary>
    /// <param name="session">The session.</param>
    internal virtual void WriteTo(TSession session)
    {
        session.Revision = Revision;
        session.Sets = Sets;
        session.AdditionalWeightKg = AdditionalWeightKg;
    }
}
