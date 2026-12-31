// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>Where a price applies. A product has at most one price per region.</summary>
public enum HoldPriceRegion
{
    Eu = 0,
    Switzerland = 1,
    UnitedKingdom = 2,
    Usa = 3,
}
