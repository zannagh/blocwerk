// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>The "Panel that wins for linked holds" setting of one wall.</summary>
/// <param name="Panels">The live panels to choose from.</param>
/// <param name="Chosen">The stored cell, when it is still one of <paramref name="Panels"/>; null means the default.</param>
/// <param name="Default">The cell that wins while nothing is chosen; null when the wall has no panels.</param>
/// <param name="IsStored">Whether a cell is stored at all, even one that no panel is at any more.</param>
public sealed record LinkedHoldWinnerSetting(
    IReadOnlyList<LinkedHoldPanelOption> Panels, (int Col, int Row)? Chosen, (int Col, int Row)? Default, bool IsStored);
