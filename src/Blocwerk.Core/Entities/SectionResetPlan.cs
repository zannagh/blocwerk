// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>
/// The next reset of a gym's section, as its setting plan has it. There is one while a date is set: the reset takes it
/// away, so it happens once. The date is a day; its moment comes from the gym's time zone when it is looked at.
/// </summary>
public class SectionResetPlan
{
    [Key]
    public Guid SectionId { get; set; }

    public DateOnly Day { get; set; }

    /// <summary>When setting is finished on that day; null for the gym's usual time.</summary>
    public TimeOnly? FinishBy { get; set; }

    /// <summary>Who set the date; null once that account was deleted.</summary>
    public Guid? SetById { get; set; }

    public DateTimeOffset SetAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>When the gym's admins were told about this day; null while they were not.</summary>
    public DateTimeOffset? NoticeSentAt { get; set; }
}
