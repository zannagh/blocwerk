// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// A beta clip's progressive bytes and its poster frame (<c>/api/beta-videos/{id}</c>, <c>/thumbnail</c>). Access mirrors
/// the wall photo routes: a share token takes the anonymous path, otherwise the caller must be a member of the clip's
/// wall. The companion app reaches the same handlers under <c>/api/v1/beta-videos</c>.
/// </summary>
public static class BetaVideoFileEndpoints
{
    public static void MapBetaVideoFiles(this WebApplication app)
    {
        // No limiter filter here: these routes also serve share links, kiosk tablets and members, whose reads are not
        // counted. Only a read the service answered for a visitor of a public wall is (CountedVisitor).
        app.MapGet("/api/beta-videos/{videoId:guid}", ServeVideoAsync);
        app.MapGet("/api/beta-videos/{videoId:guid}/thumbnail", ServeThumbnailAsync);
    }

    /// <summary>
    /// The clip's bytes, with range processing: without it a video element cannot seek, and Safari refuses to play at
    /// all because it opens every media element with a Range request.
    /// </summary>
    internal static async Task<IResult> ServeVideoAsync(
        Guid videoId,
        [FromQuery] string? token,
        HttpContext http,
        [FromServices] IBetaVideoService betaVideoService)
    {
        try
        {
            var video = await betaVideoService.GetVideoFileAsync(videoId, token);
            if (video is null)
            {
                return Results.NotFound();
            }

            if (CountedVisitor(http, video.ForVisitor) is { } refused)
            {
                return refused;
            }

            // Withhold a clip that has not been verified web-safe yet: Pending is a brand-new,
            // un-normalized upload and Processing may be mid-swap. Ready serves the normalized
            // rendition; Failed serves the ORIGINAL as a fallback so a clip that played before is
            // never made unplayable (the player renders it with a "couldn't optimize" note).
            if (video.EncodingStatus is BetaVideoEncodingStatus.Pending or BetaVideoEncodingStatus.Processing)
            {
                return Results.NotFound();
            }

            // Stream disk-backed clips straight from the file (never load them whole into memory);
            // fall back to the legacy in-database bytes.
            return video.PhysicalPath is not null
                ? Results.File(video.PhysicalPath, video.ContentType, enableRangeProcessing: true)
                : Results.File(video.Bytes!, video.ContentType, enableRangeProcessing: true);
        }
        catch (UnauthorizedAccessException)
        {
            return Results.Unauthorized();
        }
    }

    /// <summary>The clip's poster frame, or 404 when it has none.</summary>
    internal static async Task<IResult> ServeThumbnailAsync(
        Guid videoId,
        [FromQuery] string? token,
        HttpContext http,
        [FromServices] IBetaVideoService betaVideoService)
    {
        try
        {
            var thumbnail = await betaVideoService.GetThumbnailAsync(videoId, token);
            if (thumbnail is null)
            {
                return Results.NotFound();
            }

            return CountedVisitor(http, thumbnail.ForVisitor) ?? Results.File(thumbnail.Data, thumbnail.ContentType);
        }
        catch (UnauthorizedAccessException)
        {
            return Results.Unauthorized();
        }
    }

    // A visitor's copy must not outlive the uploader's consent: nobody may keep it, whole, in ranges or as a poster. And
    // a visitor of a public wall is counted per address, as on the wall's asset routes; the refusal when the bucket is
    // empty is returned. Members, kiosk tablets and share links get the answer as before, uncounted.
    private static IResult? CountedVisitor(HttpContext http, bool forVisitor)
    {
        if (!forVisitor)
        {
            return null;
        }

        http.Response.Headers.CacheControl = AssetResponse.NoStoreCacheControl;
        if (http.RequestServices?.GetService<AnonymousReadRateLimiter>() is not { } limiter || limiter.TryAcquire(http.Connection.RemoteIpAddress))
        {
            return null;
        }

        http.Response.Headers.RetryAfter = "1";
        return Results.StatusCode(StatusCodes.Status429TooManyRequests);
    }
}
