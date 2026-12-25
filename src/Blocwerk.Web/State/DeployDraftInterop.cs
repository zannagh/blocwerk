// <copyright file="DeployDraftInterop.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Microsoft.JSInterop;

namespace Blocwerk.Web.State;

/// <summary>
/// Exception-swallowing bridge to <c>window.bwDeployDrafts</c> (deploy-drafts.js): editor state kept in the browser
/// across a deploy's reload, and the notice shown after it. Every call has its own short timeout, because a pre-deploy
/// flush may reach a circuit whose browser is asleep, and interop with it would otherwise wait for a reconnect.
/// </summary>
public static class DeployDraftInterop
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Keeps <paramref name="payloadJson"/> under <paramref name="key"/> and queues <paramref name="notice"/>.</summary>
    public static async Task<bool> KeepAsync(IJSRuntime js, string key, string payloadJson, string notice, string? href = null)
    {
        // keep() answers false for a key of another identity than the page's; that is not kept either.
        try
        {
            using var cts = new CancellationTokenSource(DefaultTimeout);
            return await js.InvokeAsync<bool>("bwDeployDrafts.keep", cts.Token, key, payloadJson, notice, href).AsTask().WaitAsync(DefaultTimeout);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or OperationCanceledException or TimeoutException or System.Text.Json.JsonException)
        {
            return false;
        }
    }

    /// <summary>Queues a notice shown on the next page load (the reload after the deploy), with optional links under it.</summary>
    public static async Task<bool> NoticeAsync(IJSRuntime js, string notice, string? href = null, IReadOnlyList<NoticeLink>? links = null)
    {
        return await TryAsync(js, DefaultTimeout, "bwDeployDrafts.notice", notice, href, links);
    }

    /// <summary>Shows a notice right now (for state the server already saved while the browser was away).</summary>
    public static async Task<bool> ShowAsync(IJSRuntime js, string notice, string? href = null)
    {
        return await TryAsync(js, DefaultTimeout, "bwDeployDrafts.show", notice, href);
    }

    /// <summary>
    /// After a server-side save: forget any copy kept on the device and queue the notice, both at once and bounded,
    /// so a browser that is away (a locked phone) costs at most one timeout and never undoes the save.
    /// </summary>
    public static async Task TellSavedAsync(IJSRuntime js, string key, string notice, string? href, TimeSpan? timeout = null)
    {
        var limit = timeout ?? DefaultTimeout;
        await Task.WhenAll(
            TryAsync(js, limit, "bwDeployDrafts.drop", key),
            TryAsync(js, limit, "bwDeployDrafts.notice", notice, href));
    }

    /// <summary>Forgets the kept state under <paramref name="key"/> (saved, or deliberately left).</summary>
    public static async Task DropAsync(IJSRuntime js, string key)
    {
        await TryAsync(js, DefaultTimeout, "bwDeployDrafts.drop", key);
    }

    /// <summary>
    /// Says that the copy just taken under <paramref name="key"/> is back in the form, with a Discard button; in the words
    /// of <paramref name="text"/> when there is more to say.
    /// </summary>
    public static async Task<bool> SayRestoredAsync(IJSRuntime js, string key, string? text = null)
    {
        return await TryAsync(js, DefaultTimeout, "bwDeployDrafts.sayRestored", key, text);
    }

    /// <summary>
    /// Takes (and forgets) the state kept under <paramref name="key"/>, or null. The browser says at once that a copy
    /// made while the page was hidden is back, unless <paramref name="quiet"/>: then the editor looks at it first and
    /// calls <see cref="SayRestoredAsync"/> itself.
    /// </summary>
    public static async Task<KeptCopy?> TakeAsync(IJSRuntime js, string key, bool quiet = false)
    {
        try
        {
            using var cts = new CancellationTokenSource(DefaultTimeout);
            return await js.InvokeAsync<KeptCopy?>("bwDeployDrafts.take", cts.Token, key, quiet).AsTask().WaitAsync(DefaultTimeout);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or OperationCanceledException or TimeoutException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    // Bounded twice over: the token for a runtime that honours it, WaitAsync for one that does not.
    private static async Task<bool> TryAsync(IJSRuntime js, TimeSpan timeout, string identifier, params object?[] args)
    {
        try
        {
            using var cts = new CancellationTokenSource(timeout);
            await js.InvokeVoidAsync(identifier, cts.Token, args).AsTask().WaitAsync(timeout);
            return true;
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or OperationCanceledException or TimeoutException)
        {
            return false;
        }
    }
}
