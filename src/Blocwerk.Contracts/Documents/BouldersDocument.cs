// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Contracts.Documents;

/// <summary>
/// The <c>boulders</c> document: the wall's boulders as the wall page lists them, historic ones included. Drafts and
/// archived boulders are in the members' and setters' classes only; nothing in it is about the reader.
/// </summary>
/// <param name="V">The schema version (<see cref="DataDocumentSchema.Version"/>).</param>
/// <param name="WallId">The wall.</param>
/// <param name="Boulders">The boulders, by id.</param>
/// <param name="WallStyles">The wall's own styles; left out when it has none. Appended last and optional.</param>
/// <param name="WallHoldTypes">The wall's own hold types; left out when it has none. Appended last and optional.</param>
public sealed record BouldersDocument(
    int V,
    Guid WallId,
    IReadOnlyList<BouldersDocumentBoulder> Boulders,
    IReadOnlyList<BouldersDocumentStyle>? WallStyles = null,
    IReadOnlyList<BouldersDocumentHoldType>? WallHoldTypes = null);
