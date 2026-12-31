// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Allowances;

/// <summary>A request for one more home wall.</summary>
/// <param name="Id">The request.</param>
/// <param name="Reason">Why, in the person's words.</param>
/// <param name="Status">Where it stands.</param>
/// <param name="CreatedAt">When it was asked.</param>
/// <param name="Answer">Why it was declined.</param>
public sealed record WallRequestView(Guid Id, string Reason, WallRequestStatus Status, DateTimeOffset CreatedAt, string? Answer)
{
    /// <summary>Gets who asked; for app admins only.</summary>
    public string? AskedBy { get; init; }

    /// <summary>Gets how many home walls they own; for app admins only.</summary>
    public int HomeWalls { get; init; }
}
