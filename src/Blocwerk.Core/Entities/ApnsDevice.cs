// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// The Apple push token of one signed-in companion app: one row per device key (<see cref="ApiKeyId"/>), so a rotated
/// token replaces the old one and revoking or deleting the key ends the pushes. Gone with the user and with the key.
/// </summary>
public class ApnsDevice
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The account the pushes are for.</summary>
    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;

    /// <summary>The device key that registered the token. Unique: one token per signed-in app.</summary>
    public Guid ApiKeyId { get; set; }

    [ForeignKey(nameof(ApiKeyId))]
    public ApiKey ApiKey { get; set; } = null!;

    /// <summary>The device token, lowercase hex. Unique: a token registered again by another key moves to it.</summary>
    [Required]
    [MaxLength(200)]
    public required string Token { get; set; }

    /// <summary>The gateway the token belongs to.</summary>
    public ApnsEnvironment Environment { get; set; }

    /// <summary>
    /// The instance address as the app knows it, echoed in every push so a tap opens the right instance when the
    /// phone is signed in to several. Null when the app did not send one.
    /// </summary>
    [MaxLength(512)]
    public string? InstanceUrl { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>When the app last registered this token.</summary>
    public DateTime LastSeenUtc { get; set; } = DateTime.UtcNow;
}
