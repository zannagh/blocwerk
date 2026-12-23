// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>
/// The refresh token Apple gave this server for a linked Apple ID, kept only to withdraw it at Apple once the link is
/// gone (account deleted, Apple ID unlinked, sign-in reset, accounts merged).
/// </summary>
/// <remarks>
/// <see cref="LinkId"/> is deliberately no foreign key: whatever removes an <see cref="AppleLink"/> leaves this row, and a
/// row without its link is what the withdrawal looks for. It names no account, so nothing readable about the person is
/// left in it after a deletion.
/// </remarks>
public class AppleGrant
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The <see cref="AppleLink"/> the token belongs to, which may be gone.</summary>
    public Guid LinkId { get; set; }

    /// <summary>The client Apple issued the token to (the website's Services ID or the app's bundle id); only it can withdraw it.</summary>
    [Required]
    [MaxLength(255)]
    public required string ClientId { get; set; }

    /// <summary>Apple's user id and the refresh token, encrypted together.</summary>
    [Required]
    public required string Protected { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the withdrawal first found the link gone; null while it is there.</summary>
    public DateTimeOffset? OrphanedAt { get; set; }

    /// <summary>When to try the withdrawal next; set together with <see cref="OrphanedAt"/>.</summary>
    public DateTimeOffset? NextTryAt { get; set; }

    /// <summary>How often Apple was asked in vain.</summary>
    public int Attempts { get; set; }
}
