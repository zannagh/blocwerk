// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// The one photo of a multipart upload, handed on as it arrives: the service writes it to disk and stops at the size
/// limit, so no upload is held in memory while it waits for its turn.
/// </summary>
internal static class WallTrainingUploadBody
{
    private const long Framing = 64 * 1024;

    public static async Task<T> ReadAsync<T>(HttpContext http, long maxBytes, Func<Stream, Task<T>> take, CancellationToken ct)
    {
        var tooLarge = $"The photo is larger than {TrainingUsage.Megabytes(maxBytes)} MB.";
        if (http.Request.ContentLength > maxBytes + Framing)
        {
            throw new TrainingRefusedException(tooLarge);
        }

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = maxBytes + Framing;
        }

        var reader = new MultipartReader(Boundary(http), http.Request.Body);
        while (await reader.ReadNextSectionAsync(ct) is { } section)
        {
            if (ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition)
                && disposition.Name.Equals("photo", StringComparison.Ordinal))
            {
                return await take(section.Body);
            }
        }

        throw new TrainingRefusedException("No photo was sent.");
    }

    private static string Boundary(HttpContext http)
    {
        var boundary = MediaTypeHeaderValue.TryParse(http.Request.ContentType, out var type)
            && type.MediaType.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase)
                ? HeaderUtilities.RemoveQuotes(type.Boundary).Value
                : null;
        return string.IsNullOrEmpty(boundary)
            ? throw new TrainingRefusedException("Expected a multipart/form-data upload.")
            : boundary;
    }
}
