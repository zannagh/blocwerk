// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>
/// One public wall in the list anyone may read: its id, its name and its cover photo. Nothing about people: no owner, no
/// member count, no "last active".
/// </summary>
/// <param name="Id">The wall.</param>
/// <param name="Name">Its name.</param>
/// <param name="PhotoSha">The sha of its cover photo (<c>/api/walls/{id}/a/{sha}</c>), or null when it has none.</param>
public sealed record PublicWallListItem(Guid Id, string Name, string? PhotoSha);
