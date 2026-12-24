// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;

namespace Blocwerk.Core.Services;

/// <summary>
/// A hold was to be changed, marked or deleted that is not there (any more): somebody else removed it. A type of its own,
/// so that a batch can leave out this one hold and save the rest.
/// </summary>
/// <param name="holdId">The hold.</param>
/// <param name="innerException">The lost save that showed it, if it was one.</param>
public sealed class HoldGoneException(Guid holdId, Exception? innerException = null)
    : InvalidOperationException(HoldRevision.HoldGone, innerException)
{
    /// <summary>The hold that is gone.</summary>
    public Guid HoldId { get; } = holdId;
}
