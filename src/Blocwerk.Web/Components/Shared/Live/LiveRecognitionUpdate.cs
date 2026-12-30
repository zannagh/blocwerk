// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Recognition.Live;

namespace Blocwerk.Web.Components.Shared.Live;

/// <summary>What js/live-recognition.js is told: where the search is, and the holds that changed.</summary>
/// <param name="Attempt">The attempt; another one starts the show over.</param>
/// <param name="Stage">What is being done.</param>
/// <param name="Total">The holds found, without the volumes.</param>
/// <param name="Back">Somebody comes back to a search under way: what is there already is shown at once.</param>
/// <param name="Holds">The holds and volumes that changed.</param>
/// <param name="Directions">The holds a pull direction is wanted for; 0 while (or because) none is suggested.</param>
/// <param name="GoesOn">At the end: the directions that are missing are still being looked for.</param>
internal sealed record LiveRecognitionUpdate(
    Guid Attempt, string Stage, int Total, bool Back, IReadOnlyList<LiveRecognitionHold> Holds, int Directions, bool GoesOn)
{
    /// <summary>The update for a preview.</summary>
    public static LiveRecognitionUpdate Of(RecognitionPreview preview, bool back) =>
        new(
            preview.Attempt,
            preview.Stage.ToString(),
            preview.HoldCount,
            back,
            [.. preview.Holds.Select(LiveRecognitionHold.Of)],
            preview.DirectionCount,
            preview.DirectionsGoOn);
}
