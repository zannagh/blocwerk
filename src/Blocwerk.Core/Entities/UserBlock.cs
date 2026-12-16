// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// One person blocking another: the blocked person's comments, beta videos and activity entries are hidden from the
/// blocker, and the pushes they cause skip the blocker. The blocked person is not told.
/// </summary>
public class UserBlock
{
    /// <summary>Who blocked.</summary>
    public Guid BlockerId { get; set; }

    [ForeignKey(nameof(BlockerId))]
    public User Blocker { get; set; } = null!;

    /// <summary>Who is blocked.</summary>
    public Guid BlockedId { get; set; }

    [ForeignKey(nameof(BlockedId))]
    public User Blocked { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
