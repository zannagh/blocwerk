// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>Somebody asking for one more home wall. Read by the person who asked and by app admins, nobody else.</summary>
public class WallRequest
{
    /// <summary>The longest text on why.</summary>
    public const int ReasonMaxLength = 300;

    /// <summary>The longest reason an app admin gives for declining.</summary>
    public const int AnswerMaxLength = 500;

    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public User User { get; set; } = null!;

    public required string Reason { get; set; }

    public WallRequestStatus Status { get; set; } = WallRequestStatus.Pending;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Gets or sets how many home walls an approval allows the person; null unless approved.</summary>
    public int? AllowedWalls { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>Gets or sets the app admin who decided.</summary>
    public Guid? DecidedByUserId { get; set; }

    /// <summary>Gets or sets why it was declined, in the app admin's words.</summary>
    public string? Answer { get; set; }
}
