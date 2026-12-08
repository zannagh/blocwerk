// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Contracts.Documents;

/// <summary>A style of the wall's own, as the <c>boulders</c> document lists it.</summary>
/// <param name="Name">The name the boulders' <c>styles</c> use.</param>
/// <param name="Flag">Its <c>BoulderStyle</c> bit, for a create or revise.</param>
/// <param name="Hidden">Not offered for tagging or browsing.</param>
public sealed record BouldersDocumentStyle(string Name, int Flag, bool Hidden);
