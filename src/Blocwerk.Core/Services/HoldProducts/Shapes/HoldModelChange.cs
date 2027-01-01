// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>A wall's shape waiting to be taken over or declined.</summary>
/// <param name="ModelId">The shape.</param>
/// <param name="Version">To send back with the decision.</param>
/// <param name="WallId">The wall it is from.</param>
/// <param name="Wall">The wall's name.</param>
/// <param name="Product">The product.</param>
/// <param name="SetMemberName">The hold of the set, or null.</param>
/// <param name="Model">The shape.</param>
/// <param name="ChangedBy">Who linked it.</param>
/// <param name="ReplacesShared">True when everybody has a shape of it already.</param>
public sealed record HoldModelChange(
    Guid ModelId,
    int Version,
    Guid WallId,
    string Wall,
    HoldProductView Product,
    string? SetMemberName,
    HoldModelView Model,
    string? ChangedBy,
    bool ReplacesShared);
