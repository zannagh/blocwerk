// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// An open invitation to help run a gym. An admin of the gym makes it and passes the link on; whoever opens it signed in
/// and accepts gets the role, once. The row goes when it is accepted or withdrawn, so a row is an unanswered invitation.
/// </summary>
public class GymInvitation
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GymId { get; set; }

    [ForeignKey(nameof(GymId))]
    public Gym Gym { get; set; } = null!;

    public GymRole Role { get; set; }

    /// <summary>Hex SHA-256 of the link's token; the token itself is shown once and never stored.</summary>
    [MaxLength(64)]
    public required string TokenHash { get; set; }

    /// <summary>The admin who made it. The invitation counts only while they are still an admin of the gym.</summary>
    public Guid InvitedById { get; set; }

    [ForeignKey(nameof(InvitedById))]
    public User InvitedBy { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset ExpiresAt { get; set; }
}
