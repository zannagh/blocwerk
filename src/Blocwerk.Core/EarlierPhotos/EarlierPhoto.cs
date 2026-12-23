// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>A wall photo that is not today's.</summary>
/// <param name="Kind">Which row it is listed by.</param>
/// <param name="Id">That row's id.</param>
/// <param name="Position">Where on the wall it is, in words.</param>
/// <param name="Generation">The wall's version it came with.</param>
/// <param name="At">When the row was made.</param>
/// <param name="Sha">The photo's hash, in hex.</param>
/// <param name="RemovedAt">When the photo was removed; null while it is still there.</param>
/// <param name="IsTodays">Whether the same picture is on the wall today, so that it cannot be removed.</param>
public sealed record EarlierPhoto(
    EarlierPhotoKind Kind, Guid Id, string Position, int Generation, DateTimeOffset At, string? Sha, DateTimeOffset? RemovedAt, bool IsTodays)
{
    /// <summary>Gets the version that replaced it. Photos that came together can go with different updates, so the list groups by this.</summary>
    public int ReplacedBy { get; init; } = Generation + 1;

    /// <summary>Gets when the wall stopped showing it: one time for all photos of one <see cref="ReplacedBy"/>.</summary>
    public DateTimeOffset Until { get; init; } = At;

    /// <summary>Gets the name of who removed it; null while it is still there.</summary>
    public string? RemovedBy { get; init; }

    /// <summary>Gets the last moment the wall's latest update can be undone, when removing this photo ends that; else null.</summary>
    public DateTimeOffset? EndsUndoOf { get; init; }
}
