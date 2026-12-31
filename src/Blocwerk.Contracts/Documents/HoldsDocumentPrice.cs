// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Contracts.Documents;

/// <summary>What a product's whole set (or the single hold) costs in one region.</summary>
/// <param name="Region">Eu, Switzerland, UnitedKingdom or Usa.</param>
/// <param name="Amount">The amount.</param>
/// <param name="Currency">EUR, CHF, GBP or USD.</param>
public sealed record HoldsDocumentPrice(string Region, decimal Amount, string Currency);
