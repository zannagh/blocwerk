// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A boulder style a wall added to the built-in ones. A boulder carries it as the bit <see cref="Flag"/> of
/// <see cref="Boulder.Styles"/>, so a row is never deleted (its bit would be reused): admins hide it instead.
/// </summary>
public class WallStyle
{
    public const int NameMaxLength = 24;

    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid WallId { get; set; }

    public BoulderStyle Flag { get; set; }

    [MaxLength(NameMaxLength)]
    public required string Name { get; set; }

    public bool IsHidden { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
