// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web;

/// <summary>
/// What a browser shows for an address that does not exist. Without a body it shows nothing at all, or saves an empty
/// file. The status stays 404, and only a page navigation gets it: the API and fetches keep their empty answer.
/// </summary>
public static class NotFoundPage
{
    // The app's stylesheet has a new name with every build, so the page carries the few rules it needs, and follows the
    // theme picked in the app (js/theme.js).
    private const string Html = """
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>Page not found - Blocwerk</title>
        <style>
        :root { color-scheme: light; --bg: #f5f4f1; --text: #2b2b33; --accent: #cf2c49; --on-accent: #fff; }
        :root[data-theme=dark] { color-scheme: dark; --bg: #0f0f18; --text: #e5e3dd; --accent: #ff5a75; --on-accent: #16162a; }
        body { margin: 0; min-height: 100vh; display: grid; place-content: center; justify-items: center; padding: 1rem;
               box-sizing: border-box; background: var(--bg); color: var(--text); font-family: system-ui, sans-serif; text-align: center; }
        a { display: inline-block; margin-top: 1rem; padding: 13px 28px; border-radius: 10px; background: var(--accent);
            color: var(--on-accent); font-weight: 600; text-decoration: none; }
        </style>
        <script>
        (function () {
            var theme = null;
            try { theme = localStorage.getItem('blocwerk-theme'); } catch (e) { }
            var dark = theme ? theme === 'dark' : matchMedia('(prefers-color-scheme: dark)').matches;
            document.documentElement.dataset.theme = dark ? 'dark' : 'light';
        })();
        </script>
        </head>
        <body>
        <h1>Page not found</h1>
        <p>There is nothing at this address. The link may be old or mistyped.</p>
        <a href="/">Back to Blocwerk</a>
        </body>
        </html>
        """;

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
