// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>A wall an administrator of the installation can pick: its name, and nothing else of it.</summary>
/// <param name="Id">The wall.</param>
/// <param name="Name">Its name.</param>
public sealed record EarlierPhotoWall(Guid Id, string Name);
