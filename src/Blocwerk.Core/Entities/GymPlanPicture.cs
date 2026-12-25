// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>The picture a gym's people trace a floor of its map from. Never shown to climbers, and nobody is stored with it.</summary>
public class GymPlanPicture
{
    public Guid GymId { get; set; }

    [ForeignKey(nameof(GymId))]
    public Gym Gym { get; set; } = null!;

    public Guid FloorId { get; set; }

    public required byte[] Content { get; set; }

    [MaxLength(64)]
    public required string ContentType { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
