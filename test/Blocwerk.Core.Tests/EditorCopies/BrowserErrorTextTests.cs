// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>What a browser's error says stays readable in the log, and what it quotes does not get there.</summary>
public sealed class BrowserErrorTextTests
{
    [Theory]
    [InlineData("Uncaught TypeError: Cannot read properties of null (reading 'getBoundingClientRect')")]
    [InlineData("TypeError: null is not an object (evaluating 'model.state.zoom')")]
    [InlineData("RangeError: Maximum call stack size exceeded")]
    [InlineData("Failed to execute 'drawImage' on 'CanvasRenderingContext2D': …", "Failed to execute 'drawImage' on '…': …")]
    public void WhatTheErrorSays_Stays(string text, string? logged = null) =>
        Assert.Equal(logged ?? text, BrowserErrorText.Clean(text));

    [Theory]
    [InlineData("SyntaxError: Unexpected token 'A', \"Anna Example\" is not valid JSON", "Anna")]
    [InlineData("Unexpected token 'o', \"[{\"n\":\"Anna\"},oops]\" is not valid JSON", "Anna")]
    [InlineData("'Anna O'Brien' is not a valid selector", "Brien")]
    [InlineData("JSON Parse error: Unexpected identifier \"Anna", "Anna")]
    [InlineData("'[data-name=\"Anna Example\"]' is not a valid selector", "Anna")]
    [InlineData("Failed to fetch https://host.example/v/s3cretKey?token=abc", "s3cretKey")]
    [InlineData("Failed to fetch dynamically imported module: /v/s3cretKey/x.js", "s3cretKey")]
    [InlineData("could not load blob:https://host.example/7f0c", "7f0c")]
    [InlineData("could not load data:image/png;base64,QUJD", "QUJD")]
    [InlineData("no account anna@example.org here", "anna")]
    [InlineData("hold 3f2504e0-4f89-11d3-9a0c-0305e82c3301 is gone", "3f2504e0")]
    [InlineData("key bwk_1a2b3c4d5e6f7a8b9c0d1e2f refused", "1a2b")]
    [InlineData("first line\n    at Anna (page:1:2)", "Anna")]
    public void WhatItQuotes_DoesNot(string text, string secret) =>
        Assert.DoesNotContain(secret, BrowserErrorText.Clean(text), StringComparison.OrdinalIgnoreCase);

    [Theory]
    [InlineData("viewport.9bp653mouy.js:12", "viewport.9bp653mouy.js:12")]
    [InlineData("s3cretKey:1", "a page")]
    [InlineData("x.js:1\nforged", "a page")]
    [InlineData(null, "a page")]
    public void ThePlace_IsAScriptsOrNone(string? where, string logged) => Assert.Equal(logged, BrowserErrorText.CleanPlace(where));
}
