// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>
/// Removes a photo the wall no longer shows, for example because a person is in it. A plain grey picture of the same size
/// takes its place, so the holds of old boulders stay where they were drawn; every copy of the photo on the server goes.
/// Wall admins only, never from a wall tablet.
/// </summary>
public interface IEarlierPhotoService
{
    /// <summary>The wall's earlier photos, newest first, the removed ones included.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The photos.</returns>
    Task<IReadOnlyList<EarlierPhoto>> ListAsync(Guid wallId, CancellationToken ct = default);

    /// <summary>Removes one for good. Does nothing when it is removed already.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="kind">Which row the photo is listed by.</param>
    /// <param name="id">That row's id.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What could not be reached, once the photo and its copies are gone.</returns>
    /// <exception cref="Services.UserFacingException">It is today's photo, or an update or capture is not finished.</exception>
    Task<EarlierPhotoRemoval> RemoveAsync(Guid wallId, EarlierPhotoKind kind, Guid id, CancellationToken ct = default);
}
