// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A visitor without an account who uploaded a training photo: no user and no way to sign in. All it owns are its
/// training projects. The browser holds the secret in a cookie; only its hash is stored.
/// </summary>
public class TrainingGuest
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>SHA-256 of the cookie's secret, hex.</summary>
    [MaxLength(64)]
    public string SecretHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The last visit; the guest and its photos go a fixed time after it.</summary>
    public DateTimeOffset LastSeenAt { get; set; }

    /// <summary>The version of <see cref="WallTraining.TrainingNotice"/> they accepted.</summary>
    public int NoticeVersion { get; set; }

    public DateTimeOffset NoticeReadAt { get; set; }
}
