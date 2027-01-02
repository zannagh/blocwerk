// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A scan of a hold kept on the site, its owner's only. The files are in the hold scan store under <see cref="Folder"/>.
/// A deleted scan keeps its ids alone, so that no phone sends it again by itself.
/// </summary>
public class HoldScan
{
    public Guid UserId { get; set; }

    /// <summary>The id the app gave the scan.</summary>
    public Guid Id { get; set; }

    /// <summary>The folder in the store, made by the server; null once a deleted scan's files are gone.</summary>
    public Guid? Folder { get; set; } = Guid.NewGuid();

    [MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    /// <summary>How the app captured it.</summary>
    [MaxLength(32)]
    public string Way { get; set; } = string.Empty;

    public DateTimeOffset? CreatedAt { get; set; }

    public HoldScanStatus Status { get; set; }

    /// <summary>All files together.</summary>
    public long Bytes { get; set; }

    /// <summary>SHA-256 of <c>scan.zip</c>.</summary>
    public byte[]? Sha256 { get; set; }

    public HoldScanStoreKind Store { get; set; }

    /// <summary>SHA-256 of <c>model.usdz</c>.</summary>
    public byte[]? ModelSha256 { get; set; }

    public byte[]? PreviewSha256 { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>When a deleted scan was given up: files completed after that were sent again.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
}
