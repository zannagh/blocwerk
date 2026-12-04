// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallUndo;

/// <summary>One panel that goes back: the undone row and the old row whose photo returns. Ids only: photos are large.</summary>
internal sealed record UndoCell(Guid UndoneId, Guid OldId, int Col, int Row)
{
    public bool IsCentre => Col == 0 && Row == 0;
}
