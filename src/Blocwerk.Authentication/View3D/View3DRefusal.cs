// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.View3D;

/// <summary>The 403 a refused 3D view token gets: a short page for a page request, a bare status for anything else.</summary>
public static class View3DRefusal
{
    public static Task WriteAsync(HttpContext context, string message)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.Headers.CacheControl = "no-store";
        if (!HttpMethods.IsGet(context.Request.Method) || context.Request.Path.StartsWithSegments("/api"))
        {
            return Task.CompletedTask;
        }

        context.Response.ContentType = "text/html; charset=utf-8";
        var text = System.Net.WebUtility.HtmlEncode(message);
        return context.Response.WriteAsync(
            "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" "
            + "content=\"width=device-width, initial-scale=1\"><title>Blocwerk</title></head><body style=\"font-family:"
            + "system-ui,sans-serif;margin:2rem;line-height:1.5\"><p>" + text + "</p></body></html>");
    }
}
