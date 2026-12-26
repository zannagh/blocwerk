// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// What a boulder in a gym is like to one climber: one row per person and boulder, with everything they say. A row with
/// nothing in it is not kept. Which votes count is <see cref="Gyms.StyleVoteQuery"/>'s rule.
/// </summary>
public class BoulderStyleVote
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid BoulderId { get; set; }

    [ForeignKey(nameof(BoulderId))]
    public Boulder Boulder { get; set; } = null!;

    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;

    /// <summary>The built-in styles they named.</summary>
    public BoulderStyle Styles { get; set; }

    /// <summary>The built-in hold types they named.</summary>
    public BoulderHoldType HoldTypes { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
