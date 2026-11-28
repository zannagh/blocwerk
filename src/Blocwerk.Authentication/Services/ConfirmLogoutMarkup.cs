// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Authentication.Services;

/// <summary>
/// The small page a signed-in browser gets from a bare <c>GET /account/logout</c>: one button that posts the sign-out
/// with an antiforgery token. Self-contained, so it renders without the app's layout or circuit.
/// </summary>
public static class ConfirmLogoutMarkup
{
    /// <summary>The page, with <paramref name="htmlEncodedToken"/> as the form's antiforgery token.</summary>
    public static string Render(string htmlEncodedToken) => $$"""
        <!DOCTYPE html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <meta name="color-scheme" content="light dark">
        <title>Sign out · Blocwerk</title>
        <style>
        body { font-family: system-ui, sans-serif; display: grid; place-items: center; min-height: 100vh; margin: 0; padding: 0 16px; }
        main { max-width: 360px; text-align: center; }
        button { font: inherit; padding: 10px 20px; border-radius: 10px; border: 1px solid currentColor; background: none; color: inherit; cursor: pointer; }
        a { display: block; margin-top: 16px; color: inherit; }
        </style>
        </head>
        <body>
        <main>
        <h1>Sign out?</h1>
        <form method="post" action="/account/logout">
        <input type="hidden" name="__RequestVerificationToken" value="{{htmlEncodedToken}}">
        <button type="submit" id="confirm-sign-out">Sign out</button>
        </form>
        <a href="/">Stay signed in</a>
        </main>
        </body>
        </html>
        """;
}
