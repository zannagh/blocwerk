// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>
/// The way of an administrator of the installation to an earlier photo of a wall they are no member of, for somebody who
/// asked for its removal. It shows the earlier photos, only to find the right one, and nothing else of the wall. Every
/// look and every removal is logged with who it was. Never from a wall tablet.
/// </summary>
public interface IEarlierPhotoAdministration
{
    /// <summary>The walls with this in their name, or the one wall whose address this is.</summary>
    /// <param name="nameOrAddress">Part of a name, or the address of a page of the wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The walls, at most <see cref="EarlierPhotoService.WallLimit"/>.</returns>
    Task<IReadOnlyList<EarlierPhotoWall>> FindWallsAsync(string? nameOrAddress, CancellationToken ct = default);

    /// <summary>The wall's earlier photos, without the ones it still shows today. Logged.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The photos.</returns>
    Task<IReadOnlyList<EarlierPhoto>> LookAsync(Guid wallId, CancellationToken ct = default);

    /// <summary>One earlier photo. Logged.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="kind">Which row the photo is listed by.</param>
    /// <param name="id">That row's id.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The photo; null when it is not there, removed, or on the wall today.</returns>
    Task<EarlierPhotoFile?> PhotoAsync(Guid wallId, EarlierPhotoKind kind, Guid id, CancellationToken ct = default);

    /// <summary>Removes one for good, as <see cref="IEarlierPhotoService.RemoveAsync"/>. Logged.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="kind">Which row the photo is listed by.</param>
    /// <param name="id">That row's id.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What could not be reached.</returns>
    Task<EarlierPhotoRemoval> RemoveAsAdministratorAsync(Guid wallId, EarlierPhotoKind kind, Guid id, CancellationToken ct = default);
}
