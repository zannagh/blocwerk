// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The gallery photo that was deleted.</summary>
/// <param name="ImageId">The deleted photo.</param>
public sealed record DeviceGalleryDeletion(Guid ImageId);
