// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Encodings.Web;

namespace Blocwerk.Web;

/// <summary>
/// A whole page with one notice and one way on, for an answer that would otherwise be empty: <see cref="NotFoundPage"/>
/// and <see cref="LostFormPage"/>.
/// </summary>
internal static class NoticeMarkup
{
    /// <summary>The page. The texts are ours and go in as they are; the address is encoded.</summary>
    // The app's stylesheet has a new name with every build, so the page carries the few rules it needs, and follows the
    // theme picked in the app (js/theme.js).
    public static string Page(string title, string text, string href, string link) => $$"""
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{{title}} - Blocwerk</title>
        <style>
        :root { color-scheme: light; --bg: #f5f4f1; --text: #2b2b33; --accent: #cf2c49; --on-accent: #fff; }
        :root[data-theme=dark] { color-scheme: dark; --bg: #0f0f18; --text: #e5e3dd; --accent: #ff5a75; --on-accent: #16162a; }
        body { margin: 0; min-height: 100vh; display: grid; place-content: center; justify-items: center; padding: 1rem;
               box-sizing: border-box; background: var(--bg); color: var(--text); font-family: system-ui, sans-serif; text-align: center; }
        p { max-width: 34rem; }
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
        <h1>{{title}}</h1>
        <p>{{text}}</p>
        <a href="{{HtmlEncoder.Default.Encode(href)}}">{{link}}</a>
        </body>
        </html>
        """;
}
