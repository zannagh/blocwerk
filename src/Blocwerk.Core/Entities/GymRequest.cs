// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// Somebody asking for a gym to be added. No gym exists until an app admin approves it; the row then names the gym and
/// stays as the record of who decided and when. Read by the person who asked and by app admins, nobody else.
/// </summary>
public class GymRequest
{
    /// <summary>The longest website address.</summary>
    public const int WebsiteMaxLength = 256;

    /// <summary>The longest text on why the gym should be added.</summary>
    public const int ReasonMaxLength = 1000;

    /// <summary>The longest reason an app admin gives for declining.</summary>
    public const int AnswerMaxLength = 500;

    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public User User { get; set; } = null!;

    /// <summary>Gets or sets the gym's name; after an approval, as the app admin left it.</summary>
    public required string Name { get; set; }

    /// <summary>Gets or sets the gym's address or town; after an approval, as the app admin left it.</summary>
    public required string Address { get; set; }

    /// <summary>Gets or sets the gym's website, http or https only.</summary>
    public string? Website { get; set; }

    public GymRelation Relation { get; set; }

    /// <summary>Gets or sets why the gym should be added, in the person's words.</summary>
    public required string Reason { get; set; }

    public GymRequestStatus Status { get; set; } = GymRequestStatus.Pending;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>Gets or sets the app admin who decided.</summary>
    public Guid? DecidedByUserId { get; set; }

    /// <summary>Gets or sets why it was declined, in the app admin's words.</summary>
    public string? Answer { get; set; }

    /// <summary>Gets or sets the gym an approval created; null again when that gym is deleted.</summary>
    public Guid? GymId { get; set; }

    public Gym? Gym { get; set; }
}
