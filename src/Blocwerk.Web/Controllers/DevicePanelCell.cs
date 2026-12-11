// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A panel cell of the wall's grid.</summary>
/// <param name="Col">The grid column.</param>
/// <param name="Row">The grid row.</param>
public sealed record DevicePanelCell(int Col, int Row);
