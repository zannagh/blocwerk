// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Contracts.Documents;

/// <summary>One hold of a product's set (<see cref="HoldsDocumentHold.SetMember"/>).</summary>
/// <param name="Id">Stays the same when the member is renamed.</param>
/// <param name="Name">Its name, such as "Hold A" or "3/12".</param>
public sealed record HoldsDocumentSetHold(Guid Id, string Name);
