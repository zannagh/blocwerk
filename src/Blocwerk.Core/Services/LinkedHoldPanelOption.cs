// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>One panel cell that can be chosen to win for linked holds.</summary>
/// <param name="Col">The grid column.</param>
/// <param name="Row">The grid row.</param>
/// <param name="Number">The panel's number as the wall page counts panels (row, then column), from 1.</param>
public sealed record LinkedHoldPanelOption(int Col, int Row, int Number);
