// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>A hangboard session as it stands.</summary>
public sealed record HangboardTotals : TrainingTotals<HangboardSession>
{
    /// <summary>The edge of the whole session.</summary>
    public required int EdgeSizeMm { get; init; }

    /// <summary>The time hung in all sets together.</summary>
    public required TimeSpan Duration { get; init; }

    /// <inheritdoc/>
    internal override void WriteTo(HangboardSession session)
    {
        base.WriteTo(session);
        session.EdgeSizeMm = EdgeSizeMm;
        session.Duration = Duration;
    }
}
