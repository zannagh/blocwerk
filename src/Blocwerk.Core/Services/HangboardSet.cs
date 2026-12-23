// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// One finished hang, to be added to the hangboard session it belongs to. Sent again unchanged after a lost answer, it
/// is not counted twice.
/// </summary>
public sealed record HangboardSet
{
    /// <summary>The key of the session it belongs to; its first set creates the session under it.</summary>
    public required Guid Key { get; init; }

    /// <summary>The key of a new session, for when the one of <see cref="Key"/> is gone or from another training.</summary>
    public required Guid FreshKey { get; init; }

    /// <summary>The edge, which holds for the whole session: the last one wins.</summary>
    public required int EdgeSizeMm { get; init; }

    /// <summary>The added weight, which holds for the whole session: the last one wins.</summary>
    public required double AdditionalWeightKg { get; init; }

    /// <summary>How long the hang was.</summary>
    public required TimeSpan Duration { get; init; }

    /// <summary>When it was stopped.</summary>
    public required DateTimeOffset At { get; init; }

    /// <summary>How many sets the session had when this one was first sent, as far as the sender knew.</summary>
    public int SetsBefore { get; init; }

    /// <summary>The summed time the session had then.</summary>
    public TimeSpan DurationBefore { get; init; }
}
