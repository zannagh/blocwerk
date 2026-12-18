// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.Public;

/// <summary>A clock a test moves by hand.</summary>
/// <param name="now">The time it starts at.</param>
internal sealed class MovableClock(DateTimeOffset now) : TimeProvider
{
    /// <summary>Gets or sets the time the clock shows.</summary>
    public DateTimeOffset Now { get; set; } = now;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => Now;
}
