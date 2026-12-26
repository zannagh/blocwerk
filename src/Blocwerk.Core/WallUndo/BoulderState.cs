// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallUndo;

/// <summary>The part of a boulder a wall update can change. <c>Lost</c> (<see cref="Entities.Boulder.LostHold"/>) is false in a record from before it was kept.</summary>
public sealed record BoulderState(
    Guid Id, bool Historic, bool Archived, bool Review, int Generation, IReadOnlyList<MarkState> Marks, Guid? Parent = null, bool Lost = false)
{
    /// <summary>Whether both have the same holds with the same marks.</summary>
    public bool SameMarks(BoulderState other) => Marks.ToHashSet().SetEquals(other.Marks);

    /// <summary>Whether both are the same in everything.</summary>
    public bool Same(BoulderState other) =>
        (Historic, Archived, Review, Generation, Parent, Lost) == (other.Historic, other.Archived, other.Review, other.Generation, other.Parent, other.Lost)
        && SameMarks(other);
}
