// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallUndo;

/// <summary>What an undo does to one boulder.</summary>
/// <param name="State">The boulder afterwards, its holds still named by their OLD ids.</param>
/// <param name="Kept">It stays with the undone version, as history.</param>
/// <param name="Edited">A person worked on it since the update, and it comes along.</param>
public sealed record BoulderUndo(BoulderState State, bool Kept, bool Edited);
