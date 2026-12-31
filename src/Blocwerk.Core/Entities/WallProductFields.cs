// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>Which fields of a product a wall changed for itself (<see cref="WallHoldProduct.Changed"/>).</summary>
[Flags]
public enum WallProductFields
{
    None = 0,
    Name = 1,
    BuyUrl = 2,
    Image = 4,
    Mounts = 8,
    SetMembers = 16,
    Prices = 32,
}
