// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>A clock that stands still between two presses until the test moves it on.</summary>
internal sealed class PressClock : TimeProvider
{
    private long ticks = TimeSpan.TicksPerDay;

    /// <inheritdoc />
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc />
    public override long GetTimestamp() => ticks;

    /// <summary>Lets time pass.</summary>
    public void Advance(TimeSpan by) => ticks += by.Ticks;
}
