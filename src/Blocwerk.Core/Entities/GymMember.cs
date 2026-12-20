// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>One person's role in a gym. The role holds on each of the gym's walls too (<c>GymWallAccess</c>).</summary>
public class GymMember
{
    public Guid GymId { get; set; }

    [ForeignKey(nameof(GymId))]
    public Gym Gym { get; set; } = null!;

    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;

    public GymRole Role { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
