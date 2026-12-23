// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web;

/// <summary>
/// What a browser shows for an address that does not exist. Without a body it shows nothing at all, or saves an empty
/// file. The status stays 404, and only a page navigation gets it: the API and fetches keep their empty answer.
/// </summary>
public static class NotFoundPage
{
    private static readonly string Html = NoticeMarkup.Page(
        "Page not found",
        "There is nothing at this address. The link may be old or mistyped.",
        "/",
        "Back to Blocwerk");

    /// <summary>Writes the page when <paramref name="http"/> is a page navigation that found nothing and has no answer yet.</summary>
    public static Task WriteAsync(HttpContext http)
    {
        if (http.Response.StatusCode != StatusCodes.Status404NotFound
            || http.Response.ContentType is not null
            || !(HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method))
            || !KioskErrorRecovery.IsDocumentNavigation(http.Request))
        {
            return Task.CompletedTask;
        }

        http.Response.Headers.CacheControl = "no-store";
        http.Response.ContentType = "text/html; charset=utf-8";
        return http.Response.WriteAsync(Html);
    }
}
