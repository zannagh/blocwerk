// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallUndo;

namespace Blocwerk.Web.Controllers;

/// <summary>What undoing the last update would do, for the question before it.</summary>
/// <param name="RecordId">The update.</param>
/// <param name="Version">Sent back with the undo: a wall that changed since is refused.</param>
/// <param name="AppliedAt">When the update was confirmed.</param>
/// <param name="Until">The last moment it can be undone.</param>
/// <param name="Panels">How many panels go back.</param>
/// <param name="BouldersKept">Boulders that cannot come along and become historic, by name.</param>
/// <param name="BouldersEdited">Boulders changed or set since that come along and need a check, by name.</param>
/// <param name="HoldsLeft">Holds edited or added since, whose work does not come along, by name.</param>
/// <param name="HoldsBack">Holds deleted since that come back, by name.</param>
/// <param name="LinksLost">Hold links made since that cannot come along.</param>
/// <param name="Model">What happens to the 3D model: <c>unchanged</c>, <c>earlier</c> or <c>hidden</c>.</param>
public sealed record UpdateUndoOffer(
    Guid RecordId,
    string Version,
    DateTimeOffset AppliedAt,
    DateTimeOffset Until,
    int Panels,
    IReadOnlyList<string> BouldersKept,
    IReadOnlyList<string> BouldersEdited,
    IReadOnlyList<string> HoldsLeft,
    IReadOnlyList<string> HoldsBack,
    int LinksLost,
    string Model)
{
    /// <summary>The preview as the app reads it.</summary>
    internal static UpdateUndoOffer Of(WallUndoPreview preview) => new(
        preview.RecordId,
        preview.Version,
        preview.AppliedAt,
        preview.Until,
        preview.Panels,
        preview.BouldersKept,
        preview.BouldersEdited,
        preview.HoldsLeft,
        preview.HoldsBack,
        preview.LinksLost,
        preview.Model switch
        {
            WallUndoModelKind.Earlier => "earlier",
            WallUndoModelKind.Hidden => "hidden",
            _ => "unchanged",
        });
}
