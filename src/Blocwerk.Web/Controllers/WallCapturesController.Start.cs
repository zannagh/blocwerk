// <copyright file="WallCapturesController.Start.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Capture;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>Scale reference and start of a draft, plus the shared plumbing of the capture routes.</summary>
public sealed partial class WallCapturesController
{
    /// <summary>
    /// "Make sizes exact" for a markerless capture: two points on one of the draft's photos ({photoIndex, a: [x, y],
    /// b: [x, y]} in stored-photo pixels) and the millimetres between them ({mm}). 409 with the reason when unusable.
    /// </summary>
    [HttpPut("{captureId:guid}/scale-reference")]
    public Task<IActionResult> SetScaleReference(Guid wallId, Guid captureId, [FromBody] CaptureScaleReference reference) =>
        ForCaptureAsync(wallId, captureId, async () =>
        {
            await captures.SetScaleReferenceAsync(captureId, reference);
            return NoContent();
        });

    /// <summary>Removes the draft's measured distance (the solve then estimates the sizes).</summary>
    [HttpDelete("{captureId:guid}/scale-reference")]
    public Task<IActionResult> RemoveScaleReference(Guid wallId, Guid captureId) =>
        ForCaptureAsync(wallId, captureId, async () =>
        {
            await captures.SetScaleReferenceAsync(captureId, null);
            return NoContent();
        });

    /// <summary>
    /// Starts the draft, always measured from the photo features. The request's marker fields (segments, levelPairs,
    /// geometryMode) are accepted from older clients and ignored. 202 when it is queued, 422 with the problems when it
    /// cannot start (nothing changes then).
    /// </summary>
    [HttpPost("{captureId:guid}/start")]
    public Task<IActionResult> Start(Guid wallId, Guid captureId, [FromBody] CaptureStartRequest? request) =>
        ForCaptureAsync(wallId, captureId, async () =>
        {
            var problems = await captures.StartAsync(captureId, request?.Notes, request?.Quality ?? SplatQuality.High);
            return problems.Count > 0
                ? UnprocessableEntity(new CaptureStartProblems(problems))
                : Accepted(new CaptureStartResponse(captureId, []));
        });

    /// <summary>The route's wall guard, then 404 unless the capture belongs to that wall, then the action.</summary>
    private Task<IActionResult> ForCaptureAsync(Guid wallId, Guid captureId, Func<Task<IActionResult>> action) =>
        RunAsync(wallId, async () =>
        {
            WallCaptureSummary? capture;
            try
            {
                capture = await captures.GetCaptureAsync(captureId);
            }
            catch (UserFacingException)
            {
                capture = null;
            }

            return capture?.WallId == wallId ? await action() : NotFound(new ApiErrorResponse("There is no such capture on this wall."));
        });

        /// <summary>One photo into the draft; a refusal becomes the item's error (a gate refusal still ends the request).</summary>
    private async Task<CapturePhotoUploadItem> AddPhotoAsync(Guid captureId, string? name, byte[]? bytes, CancellationToken ct)
    {
        if (bytes is null)
        {
            return new CapturePhotoUploadItem(name, null, $"{name ?? "The photo"} is larger than {options.MaxPhotoBytes / (1024 * 1024)} MB.");
        }

        try
        {
            return new CapturePhotoUploadItem(name, await captures.AddPhotoAsync(captureId, name, bytes, ct), null);
        }
        catch (UserFacingException ex)
        {
            return new CapturePhotoUploadItem(name, null, ex.Message);
        }
        catch (InvalidDataException)
        {
            // A corrupt image fails in the metadata stripper; one bad file must not end the upload.
            return new CapturePhotoUploadItem(name, null, $"{name ?? "The photo"} couldn't be read.");
        }
        catch (InvalidOperationException ex)
        {
            Logger.LogWarning(ex, "Capture {CaptureId}: photo {FileName} could not be stored", captureId, name);
            return new CapturePhotoUploadItem(name, null, $"{name ?? "The photo"} could not be stored.");
        }
    }

    /// <summary>Lets a whole batch in (up to the draft's photo limit at the largest photo size); each part is capped on its own.</summary>
    private void AllowPhotoBatchBody()
    {
        if (HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = (options.MaxPhotos * (options.MaxPhotoBytes + (64 * 1024))) + (1024 * 1024);
        }
    }
}
