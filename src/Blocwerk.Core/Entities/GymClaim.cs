// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// Somebody asking to maintain a gym that exists. Nothing changes until an app admin approves; the row then stays as the
/// record of who decided and when. Read by the person who asked and by app admins, nobody else.
/// </summary>
public class GymClaim
{
    /// <summary>The longest text on why the person should maintain the gym.</summary>
    public const int ReasonMaxLength = GymRequest.ReasonMaxLength;

    /// <summary>The longest reason an app admin gives for declining.</summary>
    public const int AnswerMaxLength = GymRequest.AnswerMaxLength;

    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GymId { get; set; }

    public Gym Gym { get; set; } = null!;

    public Guid UserId { get; set; }

    public User User { get; set; } = null!;

    /// <summary>Gets or sets what the person has to do with the gym.</summary>
    public GymRelation Relation { get; set; }

    /// <summary>Gets or sets why they should maintain it, in their words.</summary>
    public required string Reason { get; set; }

    public GymRequestStatus Status { get; set; } = GymRequestStatus.Pending;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>Gets or sets the app admin who decided.</summary>
    public Guid? DecidedByUserId { get; set; }

    /// <summary>Gets or sets why it was declined, in the app admin's words.</summary>
    public string? Answer { get; set; }
}
