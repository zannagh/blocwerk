// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Contracts.Documents;

/// <summary>A hold type of the wall's own, as the <c>boulders</c> document lists it.</summary>
/// <param name="Name">The name the boulders' <c>holdTypes</c> use.</param>
/// <param name="Flag">Its <c>BoulderHoldType</c> bit, for <c>knownHoldTypes</c> on a revise.</param>
/// <param name="Hidden">Not offered for tagging or browsing.</param>
public sealed record BouldersDocumentHoldType(string Name, int Flag, bool Hidden);
