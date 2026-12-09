// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Services;

/// <summary>
/// A wall's own hold types. Changing them is for the wall's admins and its owner, never from a wall tablet; a refused
/// name or a full wall is a <see cref="UserFacingException"/>.
/// </summary>
public interface IWallHoldTypeService
{
    /// <summary>The wall's hold types, built-in and its own. The caller has already decided that the reader may see the wall.</summary>
    Task<BoulderHoldTypeCatalog> GetCatalogAsync(Guid wallId);

    /// <summary>Adds a hold type of the wall's own.</summary>
    Task<WallHoldTypeDefinition> AddAsync(Guid wallId, string name);

    /// <summary>Renames one of the wall's own hold types; every boulder that carries it shows the new name.</summary>
    Task RenameAsync(Guid wallId, BoulderHoldType flag, string name);

    /// <summary>Hides one of the wall's own hold types, or brings it back. Boulders keep it either way.</summary>
    Task SetHiddenAsync(Guid wallId, BoulderHoldType flag, bool hidden);
}
