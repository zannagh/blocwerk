// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.WallUndo;

/// <summary>Everything one undo will do.</summary>
internal sealed record WallUndoPlan(
    WallUpdateRecord Record,
    string Version,
    IReadOnlyList<UndoCell> Cells,
    IReadOnlyList<Hold> OldHolds,
    IReadOnlyList<BoulderUndo> Boulders,
    LinkUndo Links,
    IReadOnlyList<Hold> HoldsLeft,
    IReadOnlyList<Hold> HoldsBack,
    WallUndoModel Model,
    WallState Before)
{
    public Guid WallId => Record.WallId;

    public int NewGeneration => Record.ToGeneration + 1;
}
