// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Shared.Ui.Inventory;

/// <summary>How many holds of one inventory group are on one panel.</summary>
/// <param name="Panel">The panel's name for people ("Centre panel", "Right panel"), or where a hold off the photos is.</param>
/// <param name="Count">How many.</param>
public sealed record HoldInventoryPanelCount(string Panel, int Count);
