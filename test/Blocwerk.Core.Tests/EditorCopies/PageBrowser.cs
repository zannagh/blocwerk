// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.Json;
using Microsoft.JSInterop;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// The browser as far as the editor asks it: a photo of 1000 by 1000 pixels at the window's corner, no stored preference, and
/// yes to every question. It keeps the keys the page claims last, the one thing of the browser a copy shows.
/// </summary>
internal sealed class PageBrowser : IJSRuntime, IJSObjectReference
{
    private const double PhotoPixels = 1000;

    /// <summary>The keys the page claims, as it last said.</summary>
    public string Keys { get; private set; } = string.Empty;

    /// <inheritdoc />
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
    {
        switch (identifier)
        {
            case "wallEditor.getRelativePosition":
                var place = string.Create(CultureInfo.InvariantCulture, $"{{\"X\":{Photo(args![1])},\"Y\":{Photo(args[2])}}}");
                return new(JsonSerializer.Deserialize<TValue>(place)!);
            case "import":
                return new((TValue)(object)this);
            case "confirm":
                return new((TValue)(object)true);
            case "bwKeys.register" or "bwKeys.setKeys":
                Keys = string.Join(' ', (string[])args![^1]!);
                break;
        }

        return new(default(TValue)!);
    }

    /// <inheritdoc />
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
        InvokeAsync<TValue>(identifier, args);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static double Photo(object? pixels) => Convert.ToDouble(pixels, CultureInfo.InvariantCulture) / PhotoPixels;
}
