// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Recognition.Live;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>What the recognition of a photo has found so far, to draw on the photo while it runs.</summary>
/// <param name="Attempt">The attempt. When it is another one than before, forget every hold and start over.</param>
/// <param name="Version">Counts up with every change; send it back as <c>since</c>.</param>
/// <param name="Stage">
/// <c>Detecting</c> (nothing to show yet), <c>Outlining</c> (every box is there, outlines arrive), <c>Saving</c>,
/// <c>Directing</c> (the holds are stored, pull directions arrive), <c>Done</c> (read the wall or the training photo now) or <c>Failed</c>. Treat any other word as still working.
/// </param>
/// <param name="HoldCount">The holds found, without the volumes.</param>
/// <param name="VolumeCount">The volumes found.</param>
/// <param name="TracedCount">The holds and volumes whose outline was looked for.</param>
/// <param name="DirectionCount">The holds a pull direction is wanted for; 0 while (or because) none is suggested, and always for who may not edit the holds.</param>
/// <param name="DirectedCount">Those of them the model has answered for. Fewer than <c>directionCount</c> at <c>Done</c>: <c>directionsPending</c> says whether more may come.</param>
/// <param name="DirectionsPending">
/// Whether the server is still working on the directions that are missing: always at <c>Directing</c>;
/// at <c>Done</c> more may still come onto the stored holds when it is true, and they stay missing when it is false.
/// Not updated after <c>Done</c>, and no promise: the server can give up.
/// </param>
/// <param name="Holds">Those that changed after <c>since</c>, each complete: replace the one with the same number.</param>
public sealed record DeviceRecognitionPreview(
    Guid Attempt,
    int Version,
    string Stage,
    int HoldCount,
    int VolumeCount,
    int TracedCount,
    int DirectionCount,
    int DirectedCount,
    bool DirectionsPending,
    IReadOnlyList<DeviceRecognitionPreviewHold> Holds)
{
    /// <summary>
    /// The answer for a caller who may see the photo: 204 when nothing is being recognised. An <paramref name="editor"/> may edit
    /// the holds; only they hear of suggested directions.
    /// </summary>
    internal static IActionResult Answer(RecognitionPreviews? previews, Guid subject, Guid? attempt, int since, bool editor) =>
        previews?.Read(subject, attempt, since) is { } preview
            ? new OkObjectResult(From(editor ? preview : preview.WithoutDirections()))
            : new NoContentResult();

    private static DeviceRecognitionPreview From(RecognitionPreview preview) =>
        new(
            preview.Attempt,
            preview.Version,
            preview.Stage.ToString(),
            preview.HoldCount,
            preview.VolumeCount,
            preview.TracedCount,
            preview.DirectionCount,
            preview.DirectedCount,
            // The view may end while the model still loads: then nobody knows yet whether any direction is wanted.
            preview.Stage == RecognitionPreviewStage.Directing || (preview.DirectionsGoOn && preview.DirectionCount > 0),
            [.. preview.Holds.Select(DeviceRecognitionPreviewHold.From)]);
}
