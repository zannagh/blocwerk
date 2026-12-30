// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Recognition.Live;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>What the recognition of a photo has found so far, to draw on the photo while it runs.</summary>
/// <param name="Attempt">The attempt. When it is another one than before, forget every hold and start over.</param>
/// <param name="Version">Counts up with every change; send it back as <c>since</c>.</param>
/// <param name="Stage">
/// <c>Detecting</c> (nothing to show yet), <c>Outlining</c> (every box is there, outlines arrive), <c>Saving</c>, <c>Done</c> (read the
/// wall or the training photo now) or <c>Failed</c>. Treat any other word as still working.
/// </param>
/// <param name="HoldCount">The holds found, without the volumes.</param>
/// <param name="VolumeCount">The volumes found.</param>
/// <param name="TracedCount">The holds and volumes whose outline was looked for.</param>
/// <param name="Holds">Those that changed after <c>since</c>, each complete: replace the one with the same number.</param>
public sealed record DeviceRecognitionPreview(
    Guid Attempt,
    int Version,
    string Stage,
    int HoldCount,
    int VolumeCount,
    int TracedCount,
    IReadOnlyList<DeviceRecognitionPreviewHold> Holds)
{
    /// <summary>The answer for a caller who may see the photo: 204 when nothing is being recognised.</summary>
    internal static IActionResult Answer(RecognitionPreviews? previews, Guid subject, Guid? attempt, int since) =>
        previews?.Read(subject, attempt, since) is { } preview ? new OkObjectResult(From(preview)) : new NoContentResult();

    private static DeviceRecognitionPreview From(RecognitionPreview preview) =>
        new(
            preview.Attempt,
            preview.Version,
            preview.Stage.ToString(),
            preview.HoldCount,
            preview.VolumeCount,
            preview.TracedCount,
            [.. preview.Holds.Select(DeviceRecognitionPreviewHold.From)]);
}
