// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Corrections;

namespace Blocwerk.Web.Components.Shared.ModelCheck;

/// <summary>The words of the page on which a left-out piece is added to a wall.</summary>
public static class MissingPieceWords
{
    /// <summary>For everybody who does not administer the wall, also when there is no such wall.</summary>
    public const string AdminsOnly = "Only the wall's owner and admins can add a surface to it.";

    /// <summary>For a wall whose scan left nothing to add.</summary>
    public const string Nothing =
        "The scan of this wall has no piece it was unsure about. A part that is missing was left out altogether, and there is no way yet to add it afterwards.";

    /// <summary>The id of a piece's entry on the page.</summary>
    /// <param name="number">Its number.</param>
    /// <returns>The id.</returns>
    public static string Anchor(int number) => $"piece-{number}";

    /// <summary>The picture in words.</summary>
    /// <param name="state">The wall and its pieces.</param>
    /// <returns>The surfaces, then each piece.</returns>
    public static string Picture(WallLeftOut state)
    {
        var pieces = state.Pieces.Select(p => $" Piece {p.Number}: {ModelCheckWords.Size(p.Facet)}, left out.");
        return $"Front view of the wall: {string.Join("; ", state.Surfaces.Select(ModelCheckWords.Surface))}.{string.Concat(pieces)}";
    }
}
