// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>One training download: who took it, which window it covered and what was in it.</summary>
public class TrainingExport
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The administrator. Not a foreign key: the record must survive that account.</summary>
    public Guid AdminUserId { get; set; }

    public DateTimeOffset At { get; set; }

    /// <summary>The start of the window asked for; null for everything.</summary>
    public DateTimeOffset? Since { get; set; }

    /// <summary>The end of the window: pass it as the next download's start so nothing is missed.</summary>
    public DateTimeOffset Until { get; set; }

    public int Bundles { get; set; }

    public int Withdrawn { get; set; }
}
