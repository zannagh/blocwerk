// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallUndo;

/// <summary>What an undo would do, for the screen before it is confirmed.</summary>
/// <param name="RecordId">The update.</param>
/// <param name="AppliedAt">When it was confirmed.</param>
/// <param name="Until">The last moment it can be undone.</param>
/// <param name="Version">Sent back with the confirm: a wall that changed since is refused.</param>
/// <param name="Panels">How many panels go back.</param>
/// <param name="BouldersKept">Boulders that stay with the undone version as history, by name.</param>
/// <param name="BouldersEdited">Boulders worked on since that come along and need a check, by name.</param>
/// <param name="HoldsLeft">Holds edited or added since; that work stays with the undone version.</param>
/// <param name="HoldsBack">Holds deleted since the update that come back, by name.</param>
/// <param name="LinksLost">Hold links made since that have no counterpart.</param>
/// <param name="Model">What happens to the 3D model.</param>
public sealed record WallUndoPreview(
    Guid RecordId,
    DateTimeOffset AppliedAt,
    DateTimeOffset Until,
    string Version,
    int Panels,
    IReadOnlyList<string> BouldersKept,
    IReadOnlyList<string> BouldersEdited,
    IReadOnlyList<string> HoldsLeft,
    IReadOnlyList<string> HoldsBack,
    int LinksLost,
    WallUndoModelKind Model);
