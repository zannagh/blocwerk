// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Web.Components.Shared.Live;
using Microsoft.JSInterop;

namespace Blocwerk.Core.Tests.LiveRecognition;

/// <summary>The browser's side of the live view: the module, and the view it attaches, which notes what it is told.</summary>
internal sealed class LiveViewBrowser : IJSRuntime, IJSObjectReference
{
    private readonly ConcurrentQueue<LiveRecognitionUpdate> updates = new();
    private int disposedViews;

    /// <summary>What the view was told, without the mere signs of life.</summary>
    public IReadOnlyList<LiveRecognitionUpdate> Updates => [.. updates];

    /// <summary>What the view answers.</summary>
    public string State { get; set; } = "playing";

    /// <summary>The next updates that get lost with the connection.</summary>
    public int Lost { get; set; }

    /// <summary>Whether the script cannot be loaded.</summary>
    public bool NoScript { get; set; }

    /// <summary>How many views were taken down.</summary>
    public int DisposedViews => disposedViews;

    /// <inheritdoc/>
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

    /// <inheritdoc/>
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
    {
        switch (identifier)
        {
            case "import" when NoScript:
                return ValueTask.FromException<TValue>(new JSException("no script"));
            case "import" or "attach":
                return ValueTask.FromResult((TValue)(object)this);
            case "update":
                if (args is [LiveRecognitionUpdate update])
                {
                    if (Lost > 0)
                    {
                        Lost--;
                        return ValueTask.FromException<TValue>(new TaskCanceledException());
                    }

                    updates.Enqueue(update);
                }

                return ValueTask.FromResult((TValue)(object)State);
            case "dispose":
                Interlocked.Increment(ref disposedViews);
                return ValueTask.FromResult(default(TValue)!);
            default:
                throw new InvalidOperationException(identifier);
        }
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
