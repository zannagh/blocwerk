// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Corrections;

/// <summary>The refusals of adding a left-out piece.</summary>
public static class LeftOutWords
{
    /// <summary>The model on the page is no longer the wall's.</summary>
    public const string ModelChanged = "The wall's 3D model changed while you were looking. Nothing was added.";

    /// <summary>The piece was added meanwhile, or never was one.</summary>
    public const string PieceGone = "That piece is not left out any more. Nothing was added.";

    /// <summary>The sentence of a block; empty for none.</summary>
    /// <param name="block">The block.</param>
    /// <returns>The sentence.</returns>
    public static string Sentence(LeftOutBlock block) => block switch
    {
        LeftOutBlock.Update => "An update of this wall is open. Finish or discard it first, then add the piece.",
        LeftOutBlock.Processing => "A scan of this wall is being processed. Add the piece once that is done.",
        LeftOutBlock.UnknownChanges => "The changes made to the 3D model since the scan cannot be followed, so no piece can be added.",
        LeftOutBlock.KeptResult => "A scan's result is still waiting to be brought in. Retry that scan or remove it first, then add the piece.",
        _ => string.Empty,
    };
}
