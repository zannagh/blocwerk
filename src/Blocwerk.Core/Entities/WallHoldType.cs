// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A hold type a wall added to the built-in ones. A boulder carries it as the bit <see cref="Flag"/> of
/// <see cref="Boulder.HoldTypes"/>, so a row is never deleted (its bit would be reused): admins hide it instead.
/// </summary>
public class WallHoldType
{
    public const int NameMaxLength = 24;

    private string name = string.Empty;

    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid WallId { get; set; }

    public BoulderHoldType Flag { get; set; }

    [MaxLength(NameMaxLength)]
    public required string Name
    {
        get => name;
        set => (name, NormalizedName) = (value, value.ToUpperInvariant());
    }

    /// <summary>The name without its casing, unique per wall in the database.</summary>
    [MaxLength(NameMaxLength)]
    public string NormalizedName { get; private set; } = string.Empty;

    public bool IsHidden { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
