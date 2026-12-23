// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// One of the codes that stand in for a lost authenticator, once: at signing in and at switching two-factor off. Using it
/// deletes the row. The code itself is shown when it is made and stored nowhere.
/// </summary>
public class RecoveryCode
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;

    /// <summary>The SHA-256 of account and code (<see cref="SecondFactor.RecoveryCodeFormat.Hash"/>), as lower-case hex.</summary>
    [Required]
    [MaxLength(64)]
    public required string CodeHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
