// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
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
        // counted. A read that takes the visitor's path is, before that path's queries (HttpVisitorReadBudget).
        app.MapGet("/api/beta-videos/{videoId:guid}", ServeVideoAsync)
            .WithMetadata(new OpenApiAppRouteAttribute())
            .Produces<Stream>(StatusCodes.Status200OK, "application/octet-stream")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status429TooManyRequests);
        app.MapGet("/api/beta-videos/{videoId:guid}/thumbnail", ServeThumbnailAsync)
            .WithMetadata(new OpenApiAppRouteAttribute())
            .Produces<Stream>(StatusCodes.Status200OK, "application/octet-stream")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status429TooManyRequests);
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

            NoStoreForVisitor(http, video.ForVisitor);

            // Withhold a clip that has not been verified web-safe yet: Pending is a brand-new,
            // un-normalized upload and Processing may be mid-swap. Ready serves the normalized
            // rendition; Failed serves the clip as uploaded, without its metadata, so one that played
            // before is not made unplayable (the player renders it with a "couldn't optimize" note). A
            // file not known to be clean is not even found for a stranger (BetaVideoGrants).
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
        catch (VisitorReadLimitedException)
        {
            return Limited(http);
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

            NoStoreForVisitor(http, thumbnail.ForVisitor);
            return Results.File(thumbnail.Data, thumbnail.ContentType);
        }
        catch (UnauthorizedAccessException)
        {
            return Results.Unauthorized();
        }
        catch (VisitorReadLimitedException)
        {
            return Limited(http);
        }
    }

    // A visitor's copy must not outlive the uploader's consent: nobody may keep it, whole, in ranges or as a poster.
    // Members and share links get the answer as before.
    private static void NoStoreForVisitor(HttpContext http, bool forVisitor)
    {
        if (forVisitor)
        {
            http.Response.Headers.CacheControl = AssetResponse.NoStoreCacheControl;
        }
    }

    // A read on a visitor's path whose address used up its budget: counted before that path did any work.
    private static IResult Limited(HttpContext http)
    {
        http.Response.Headers.CacheControl = AssetResponse.NoStoreCacheControl;
        http.Response.Headers.RetryAfter = "1";
        return Results.StatusCode(StatusCodes.Status429TooManyRequests);
    }
}
