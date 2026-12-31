// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// What an administrator chose for Wall Training on this instance. At most one row, <see cref="SingleId"/>; without it
/// the instance has what its configuration says.
/// </summary>
public class TrainingInstanceSetting
{
    public const int SingleId = 1;

    [Key]
    public int Id { get; set; } = SingleId;

    public TrainingAccessLevel Access { get; set; }

    /// <summary>The administrator who chose it. Not a foreign key: the choice outlives the account.</summary>
    public Guid SetByUserId { get; set; }

    public DateTimeOffset SetAt { get; set; }
}
