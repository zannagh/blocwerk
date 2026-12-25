// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>One published version of a gym's whole map.</summary>
public class GymPlanVersion
{
    public Guid GymId { get; set; }

    [ForeignKey(nameof(GymId))]
    public Gym Gym { get; set; } = null!;

    public int Number { get; set; }

    /// <summary>The map as JSON, without section names.</summary>
    public required string Content { get; set; }

    /// <summary>What changed, in a few words.</summary>
    [MaxLength(256)]
    public required string Summary { get; set; }

    /// <summary>Who published it; null once their account is deleted.</summary>
    public Guid? PublishedById { get; set; }

    [ForeignKey(nameof(PublishedById))]
    public User? PublishedBy { get; set; }

    public DateTimeOffset PublishedAt { get; set; }
}
