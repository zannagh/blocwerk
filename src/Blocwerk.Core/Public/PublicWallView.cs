// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Core.Public;

/// <summary>What the static page of a public wall shows a visitor: the wall's public document and its published boulders.</summary>
/// <param name="Wall">The wall's <c>Public</c> document.</param>
/// <param name="Boulders">Its published, unarchived boulders, by name; setters as the public sees them.</param>
public sealed record PublicWallView(WallDocument Wall, IReadOnlyList<BouldersDocumentBoulder> Boulders);
