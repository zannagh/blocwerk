// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.Json;
using Microsoft.JSInterop;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// The browser as far as the editor asks it: a photo of 1000 by 1000 pixels at the window's corner, no stored preference, and
/// yes to every question. It keeps what the page called, the keys it claims, and the references a script answers through.
/// </summary>
internal sealed class PageBrowser : IJSRuntime, IJSObjectReference
{
    private const double PhotoPixels = 1000;

    private readonly List<string> calls = [];
    private readonly List<object> pages = [];

    /// <summary>Whether the screen is as narrow as a phone's, as wall-phone.js would say.</summary>
    public bool IsPhone { get; init; }

    /// <summary>What happens while the page waits for the answer whether it is a phone. Once.</summary>
    public Func<Task>? WhilePhoneIsAsked { get; set; }

    /// <summary>The keys the page claims, as it last said.</summary>
    public string Keys { get; private set; } = string.Empty;

    /// <summary>What the page called since the last time this was asked; the same call twice is written once (some run on every render).</summary>
    public List<string> TakeCalls()
    {
        List<string> taken = [.. calls.Distinct()];
        calls.Clear();
        return taken;
    }

    /// <summary>Calls <paramref name="method"/> as a script does, on the object the page last gave for it.</summary>
    public async Task AnswerAsync(string method, params object?[] args)
    {
        var page = pages.FindLast(p => p.GetType().GetMethod(method) is not null)
            ?? throw new InvalidOperationException($"The page gave no script anything with {method}.");
        if (page.GetType().GetMethod(method)!.Invoke(page, args) is Task running)
        {
            await running;
        }
    }

    /// <inheritdoc />
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
    {
        foreach (var page in (args ?? []).Select(PlainText.PageOf).OfType<object>())
        {
            pages.Remove(page);
            pages.Add(page);
        }

        if (!identifier.StartsWith("bwKeys.", StringComparison.Ordinal))
        {
            calls.Add(PlainText.Call(identifier, args ?? []));
        }

        switch (identifier)
        {
            case "wallEditor.getRelativePosition":
                var place = string.Create(CultureInfo.InvariantCulture, $"{{\"X\":{Photo(args![1])},\"Y\":{Photo(args[2])}}}");
                return new(JsonSerializer.Deserialize<TValue>(place)!);
            case "import":
                return new((TValue)(object)this);
            case "bwWallPhone.open":
                return PhoneAsync<TValue>();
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

    private async ValueTask<TValue> PhoneAsync<TValue>()
    {
        if (WhilePhoneIsAsked is { } meanwhile)
        {
            WhilePhoneIsAsked = null;
            await meanwhile();
        }

        return (TValue)(object)IsPhone;
    }

    private static double Photo(object? pixels) => Convert.ToDouble(pixels, CultureInfo.InvariantCulture) / PhotoPixels;
}
