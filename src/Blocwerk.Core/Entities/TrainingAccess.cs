// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>
/// An administrator's answer about one user: on, or off once <see cref="SwitchedOffAt"/> is set. It wins over the
/// instance's "open to everybody"; a user without a row gets what the instance says.
/// </summary>
public class TrainingAccess
{
    [Key]
    public Guid UserId { get; set; }

    /// <summary>
    /// The administrator who switched it on; for a user who was never on, the one who made the row. Not a foreign key:
    /// it must survive that account.
    /// </summary>
    public Guid EnabledByUserId { get; set; }

    public DateTimeOffset EnabledAt { get; set; }

    /// <summary>Since when it is off for them; null while it is on.</summary>
    public DateTimeOffset? SwitchedOffAt { get; set; }

    /// <summary>The administrator who switched it off. Not a foreign key, like <see cref="EnabledByUserId"/>.</summary>
    public Guid? SwitchedOffByUserId { get; set; }
}
