// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>Where a gym's map stands: the draft its people share, and which version climbers see.</summary>
public class GymPlan
{
    [Key]
    public Guid GymId { get; set; }

    [ForeignKey(nameof(GymId))]
    public Gym Gym { get; set; } = null!;

    /// <summary>The draft as JSON; null while it is the published version.</summary>
    public string? Draft { get; set; }

    /// <summary>Counts every change of the draft, publishing and discarding too.</summary>
    public int Revision { get; set; }

    /// <summary>Who last changed the draft's content; null once their account is deleted.</summary>
    public Guid? DraftById { get; set; }

    [ForeignKey(nameof(DraftById))]
    public User? DraftBy { get; set; }

    public DateTimeOffset? DraftAt { get; set; }

    public int? PublishedNumber { get; set; }
}
