// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The gallery photo an upload stored, by this call or an earlier one with the same id.</summary>
/// <param name="ImageId">The stored photo.</param>
/// <param name="CapturedAt">When it was taken, or null when the photo of an earlier upload is gone.</param>
public sealed record DeviceGalleryUpload(Guid ImageId, DateTimeOffset? CapturedAt);
