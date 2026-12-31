// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>What an app admin changes of a shared product, all in one; an unset field stays.</summary>
public sealed record SharedProductEdit
{
    /// <summary>
    /// The <see cref="SharedProductVersion"/> of the product as it was read. When the product is something else by now,
    /// nothing is written (<see cref="SharedProductChangedException"/>). Null: not checked.
    /// </summary>
    public string? Read { get; init; }

    public FieldUpdate<string> Name { get; init; }

    public FieldUpdate<string?> BuyUrl { get; init; }

    public FieldUpdate<byte[]?> Image { get; init; }

    public FieldUpdate<HoldMounts> Mounts { get; init; }

    public FieldUpdate<IReadOnlyList<HoldSetMember>?> SetMembers { get; init; }

    public FieldUpdate<IReadOnlyList<HoldPrice>?> Prices { get; init; }

    public FieldUpdate<Guid> ManufacturerId { get; init; }
}
