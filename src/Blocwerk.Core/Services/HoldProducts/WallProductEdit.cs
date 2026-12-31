// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// A change of a product for one wall. Send only what the person changed: a field left out keeps what the wall has. A
/// value equal to the shared one ends the wall's own for that field. A set member without an id is a new one.
/// </summary>
public sealed record WallProductEdit
{
    public FieldUpdate<string> Name { get; init; }

    public FieldUpdate<string?> BuyUrl { get; init; }

    /// <summary>The scaled picture (<see cref="HoldProductImage"/>), or <c>Set(null)</c> for none on this wall.</summary>
    public FieldUpdate<byte[]?> Image { get; init; }

    public FieldUpdate<HoldMounts> Mounts { get; init; }

    public FieldUpdate<IReadOnlyList<HoldSetMember>?> SetMembers { get; init; }

    public FieldUpdate<IReadOnlyList<HoldPrice>?> Prices { get; init; }
}
