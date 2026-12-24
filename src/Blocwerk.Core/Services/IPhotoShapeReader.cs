// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>The shape of a wall's stored photos, so a page can size a photo's box before the browser has the photo.</summary>
public interface IPhotoShapeReader
{
    /// <summary>
    /// Width over height as a browser shows the photo (EXIF orientation applied), by panel id, or by wall id for the photo
    /// that stands for the whole wall (<see cref="CurrentWallPhoto"/>). A photo that is missing or cannot be read is left
    /// out. The caller has checked the reader's access.
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="panelIds">The panels asked for; none asks for the photo that stands for the whole wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The aspect ratios.</returns>
    Task<IReadOnlyDictionary<Guid, double>> AspectsAsync(Guid wallId, IReadOnlyCollection<Guid> panelIds, CancellationToken ct = default);
}
