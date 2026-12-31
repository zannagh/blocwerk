// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>A wall's own change in the admins' queue: the shared product next to what the wall sees.</summary>
/// <param name="WallId">The wall that changed it.</param>
/// <param name="WallName">Its name.</param>
/// <param name="Shared">The shared product.</param>
/// <param name="Wall">The product as that wall sees it.</param>
/// <param name="Changed">The fields that are the wall's own.</param>
/// <param name="ChangedBy">Who changed it last, when still known.</param>
/// <param name="Version">What the admin looked at; a later change refuses the decision.</param>
public sealed record WallProductChange(
    Guid WallId,
    string WallName,
    HoldProductView Shared,
    HoldProductView Wall,
    WallProductFields Changed,
    string? ChangedBy,
    WallProductVersion Version);
