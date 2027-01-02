// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>
/// The painted points of a surface, kept by their hash and never changed. Shapes name it in their grips; one that no
/// shape names goes with a later sweep.
/// </summary>
public class HoldGripPaint
{
    /// <summary>SHA-256 of <see cref="Data"/>, its key.</summary>
    public byte[] Sha256 { get; set; } = [];

    /// <summary>The points (<c>Services.HoldProducts.Grips.GripPaint</c>).</summary>
    public byte[] Data { get; set; } = [];

    /// <summary>When it was last written or written again: the sweep leaves a fresh one alone.</summary>
    public DateTimeOffset TouchedAt { get; set; } = DateTimeOffset.UtcNow;
}
