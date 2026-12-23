// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>One finished set of pull-ups.</summary>
public sealed record PullupSet : TrainingSet<PullupSession>
{
    /// <summary>How many.</summary>
    public required int Repetitions { get; init; }

    /// <inheritdoc/>
    public override long Amount => Repetitions;

    /// <inheritdoc/>
    public override long AmountOf(PullupSession session) => session.Repetitions;

    /// <inheritdoc/>
    internal override void AddTo(PullupSession session)
    {
        base.AddTo(session);
        session.Repetitions += Repetitions;
    }
}
