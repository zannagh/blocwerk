// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>What the whole set (or the single hold) costs in one region.</summary>
/// <param name="Region">Where.</param>
/// <param name="Amount">How much, above zero.</param>
/// <param name="Currency">EUR, CHF, GBP or USD.</param>
public sealed record HoldPrice(HoldPriceRegion Region, decimal Amount, string Currency);
