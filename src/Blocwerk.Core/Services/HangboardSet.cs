// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>One finished hang.</summary>
public sealed record HangboardSet : TrainingSet<HangboardSession>
{
    /// <summary>The edge, which holds for the whole session: the last one wins.</summary>
    public required int EdgeSizeMm { get; init; }

    /// <summary>How long the hang was.</summary>
    public required TimeSpan Duration { get; init; }

    /// <inheritdoc/>
    public override long Amount => Duration.Ticks;

    /// <summary>Always: two hangs are never equal to the microsecond.</summary>
    protected override bool MayBeIn => true;

    /// <inheritdoc/>
    public override long AmountOf(HangboardSession session) => session.Duration.Ticks;

    /// <inheritdoc/>
    internal override void AddTo(HangboardSession session)
    {
        base.AddTo(session);
        session.Duration += Duration;
        session.EdgeSizeMm = EdgeSizeMm;
    }
}
