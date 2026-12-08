// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Services;

/// <summary>
/// A wall's own boulder styles. Changing them is for the wall's admins and its owner, never from a wall tablet; a refused
/// name or a full wall is a <see cref="UserFacingException"/>.
/// </summary>
public interface IWallStyleService
{
    /// <summary>The wall's styles, built-in and its own. The caller has already decided that the reader may see the wall.</summary>
    Task<BoulderStyleCatalog> GetCatalogAsync(Guid wallId);

    /// <summary>Adds a style of the wall's own.</summary>
    Task<WallStyleDefinition> AddAsync(Guid wallId, string name);

    /// <summary>Renames one of the wall's own styles; every boulder that carries it shows the new name.</summary>
    Task RenameAsync(Guid wallId, BoulderStyle flag, string name);

    /// <summary>Hides one of the wall's own styles, or brings it back. Boulders keep it either way.</summary>
    Task SetHiddenAsync(Guid wallId, BoulderStyle flag, bool hidden);
}
