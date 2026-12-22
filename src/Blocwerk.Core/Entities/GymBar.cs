// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A person a gym's admin stopped from taking part in the gym's sections: they add, comment, rate and upload nothing
/// there. They still read, delete their own, and keep their private log by grade. It does not touch somebody who helps
/// run the gym, for as long as they do.
/// </summary>
public class GymBar
{
    /// <summary>The bar's own number, for the gym's admins: they are not told whose it is.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GymId { get; set; }

    [ForeignKey(nameof(GymId))]
    public Gym Gym { get; set; } = null!;

    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;

    /// <summary>The admin who did it; null once their account is deleted.</summary>
    public Guid? BarredById { get; set; }

    [ForeignKey(nameof(BarredById))]
    public User? BarredBy { get; set; }

    /// <summary>What kind of thing the admin saw when they set it: a comment, a clip or a boulder. Not which one.</summary>
    public ReportTargetKind? FromKind { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
