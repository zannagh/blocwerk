// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Training;

/// <summary>
/// What the hangboard and the pull-ups page share: each set is saved the moment it is finished, and the address then
/// names the session, so that a deploy, a reload or a closed page loses at most the set that is under way and one whose
/// save failed and that was not sent again yet (<see cref="SyncHoldAsync"/> can hold a deploy for those).
/// </summary>
/// <typeparam name="TSession">The kind of session.</typeparam>
/// <typeparam name="TSet">Its sets.</typeparam>
public abstract class TrainingSetsPage<TSession, TSet> : ComponentBase
    where TSession : class, ITrainingSession, new()
    where TSet : TrainingSet<TSession>
{
    private readonly SemaphoreSlim settling = new(1, 1);
    private Guid? addressKey;

    /// <summary>The key of the session to go on with; anything that is not one counts as none.</summary>
    [SupplyParameterFromQuery(Name = "session")]
    public string? Session { get; set; }

    [Inject]
    protected ITrainingService TrainingService { get; set; } = null!;

    [Inject]
    protected IJSRuntime JS { get; set; } = null!;

    [Inject]
    protected ILoggerFactory Loggers { get; set; } = null!;

    /// <summary>The sets of this page.</summary>
    protected abstract SavedSets<TSession, TSet> Saved { get; }

    /// <summary>The page's own path.</summary>
    protected abstract string Path { get; }

    /// <summary>Whether the session is finished.</summary>
    protected bool Finished { get; private set; }

    /// <summary>Whether Finish or Discard is at work.</summary>
    protected bool Closing { get; private set; }

    /// <summary>What the page has to say about the last tap.</summary>
    protected string? Notice { get; set; }

    /// <summary>"1 set", "3 sets".</summary>
    /// <param name="count">How many.</param>
    /// <returns>The words.</returns>
    protected static string Named(int count) => count == 1 ? "1 set" : $"{count} sets";

    /// <summary>Takes up the session of the address, if a set finished now still belongs to it.</summary>
    /// <param name="find">Looks for the person's own session with a key.</param>
    /// <returns>The session; null to start fresh.</returns>
    protected async Task<TSession?> GoOnAsync(Func<Guid, DateTimeOffset, Task<TSession?>> find)
    {
        if (!Guid.TryParse(Session, out var key) || key == Guid.Empty || await find(key, DateTimeOffset.UtcNow) is not { } session)
        {
            return null;
        }

        Saved.GoOnWith(session);
        addressKey = key;
        return session;
    }

    /// <summary>Says so when a set had to start a new session, and brings the address up to date.</summary>
    /// <returns>When it is done.</returns>
    protected Task SetAddedAsync()
    {
        if (Saved.StartedAnew)
        {
            Notice = "This set starts a new session. The earlier ones are under Activity, unless they were deleted.";
        }

        return SettleAsync();
    }

    /// <summary>Finishes the session.</summary>
    /// <param name="finish">Saves what is left.</param>
    /// <returns>When it is done.</returns>
    protected Task FinishAsync(Func<Task<TrainingFinish>> finish) => CloseAsync(async () =>
    {
        switch (await finish())
        {
            case TrainingFinish.Done:
                Finished = true;
                break;
            case TrainingFinish.Gone:
                Notice = "These sets were deleted elsewhere, so there is nothing to finish.";
                break;
            default:
                Notice = Saved.Unsaved == 0 ? "Not finished yet. Please try again." : null;
                break;
        }
    });

    /// <summary>Throws every set away.</summary>
    /// <returns>When it is done.</returns>
    protected Task DiscardAsync() =>
        CloseAsync(async () => Notice = await Saved.DiscardAsync() ? null : "Not discarded. Please try again.");

    /// <summary>
    /// Writes the session's key into the address, then lets go of what is held. In this order: an update that waits for the
    /// hold reloads the page the moment it is let go, and the page has to find its session again. One at a time, and what to
    /// write is read only then: Finish may be through while the address of the last set is still on its way, and that one
    /// must not have the last word.
    /// </summary>
    /// <returns>When it is done.</returns>
    protected async Task SettleAsync()
    {
        await settling.WaitAsync();
        try
        {
            await WriteAddressAsync();
            await SyncHoldAsync();
        }
        finally
        {
            settling.Release();
        }
    }

    /// <summary>Holds a deploy and the page's own reload while something would be lost.</summary>
    /// <returns>When the browser has been told.</returns>
    protected virtual Task SyncHoldAsync() => Task.CompletedTask;

    private async Task CloseAsync(Func<Task> work)
    {
        if (Closing)
        {
            return;
        }

        Closing = true;
        try
        {
            await work();
            await SettleAsync();
        }
        finally
        {
            Closing = false;
        }
    }

    private async Task WriteAddressAsync()
    {
        var key = Finished ? null : Saved.Key;
        if (key == addressKey)
        {
            return;
        }

        try
        {
            await using var module = await JS.InvokeAsync<IJSObjectReference>("import", "/js/page-address.js");
            await module.InvokeVoidAsync("setQuery", Path, "session", key?.ToString());
            addressKey = key;
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException or InvalidOperationException)
        {
            // The sets are saved all the same; only a reload would not go on with them.
            Loggers.CreateLogger(GetType()).LogDebug(ex, "The address of a training page could not be set");
        }
    }
}
