// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>What an app admin changes of a shared product besides its name, link and picture; an unset field stays.</summary>
public sealed record SharedProductEdit
{
    public FieldUpdate<HoldMounts> Mounts { get; init; }

    public FieldUpdate<IReadOnlyList<HoldSetMember>?> SetMembers { get; init; }

    public FieldUpdate<IReadOnlyList<HoldPrice>?> Prices { get; init; }

    public FieldUpdate<Guid> ManufacturerId { get; init; }
}
