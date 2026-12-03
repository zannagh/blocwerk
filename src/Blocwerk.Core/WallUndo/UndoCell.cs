// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.WallUndo;

/// <summary>One panel that goes back: the undone row and the old row whose photo returns.</summary>
internal sealed record UndoCell(WallPanel Undone, WallPanel Old);
