// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>A user an instance administrator has switched Wall Training on for. No row means off.</summary>
public class TrainingAccess
{
    [Key]
    public Guid UserId { get; set; }

    /// <summary>The administrator who switched it on. Not a foreign key: it must survive that account.</summary>
    public Guid EnabledByUserId { get; set; }

    public DateTimeOffset EnabledAt { get; set; }
}
