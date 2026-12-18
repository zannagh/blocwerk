// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Web.Controllers;

/// <summary>A wall's panels as they were at one generation, as the <c>wall</c> document spells a panel.</summary>
/// <param name="Generation">The generation asked for.</param>
/// <param name="Panels">Per grid cell the newest promoted panel at or below it, by row then column.</param>
public sealed record DeviceGenerationPanels(int Generation, IReadOnlyList<WallDocumentPanel> Panels);
