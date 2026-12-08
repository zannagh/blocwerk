// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// An edit with an <see cref="HoldEdit.ExpectedRevision"/> that would change a hold someone else changed since that
/// revision. Nothing was written.
/// </summary>
public sealed class HoldRevisionConflictException(Guid holdId, int expected, int current)
    : InvalidOperationException($"Hold {holdId} is at revision {current}, not {expected}.")
{
    /// <summary>The hold.</summary>
    public Guid HoldId { get; } = holdId;

    /// <summary>The revision the edit was made on.</summary>
    public int Expected { get; } = expected;

    /// <summary>The hold's revision now.</summary>
    public int Current { get; } = current;
}
