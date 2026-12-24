// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// Stands beside the wall editor while it is open. As long as it has unsaved changes, leaving asks first: the editor's
/// cross (<see cref="MayLeaveAsync"/>), a link and the back button (leave-guard.js), a navigation the server starts (the
/// lock), and a reload or a closed tab, where the browser itself asks.
/// </summary>
public partial class UnsavedHoldsGuard : ComponentBase, IAsyncDisposable
{
    private const string SignOutPath = "/account/logout";

    private bool unsaved;
    private TaskCompletionSource<bool>? question;
    private DotNetObjectReference<UnsavedHoldsGuard>? self;
    private Task<IJSObjectReference>? loading;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    /// <summary>
    /// Whether a way out needs no question: it stays on the page, or the server ends the session (an idle wall tablet,
    /// a session that is over), which waits for nobody. A sign-out somebody chose is asked about.
    /// </summary>
    /// <param name="from">The address of the page.</param>
    /// <param name="to">Where it goes.</param>
    /// <param name="byLink">Whether somebody pressed a link.</param>
    /// <returns>Whether to go without asking.</returns>
    public static bool GoesUnasked(Uri from, Uri to, bool byLink) =>
        (to.AbsolutePath == from.AbsolutePath && to.Authority == from.Authority) || IsForcedSignOut(to, byLink);

    /// <summary>The editor has unsaved changes now, or none any more.</summary>
    /// <param name="now">Whether it has.</param>
    /// <returns>A task.</returns>
    public async Task SetUnsavedAsync(bool now)
    {
        if (now == unsaved)
        {
            return;
        }

        unsaved = now;
        StateHasChanged();
        await TellBrowserAsync(now);
    }

    /// <summary>A link or the back button was pressed, from leave-guard.js.</summary>
    /// <returns>Whether the page may be left.</returns>
    [JSInvokable]
    public Task<bool> AskToLeave() => MayLeaveAsync();

    /// <summary>Asks if there is something to lose.</summary>
    /// <returns>Whether the editor may be left.</returns>
    public Task<bool> MayLeaveAsync() => unsaved ? AskAsync(CancellationToken.None) : Task.FromResult(true);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Answer(false);
        if (unsaved)
        {
            unsaved = false;
            await TellBrowserAsync(false);
        }

        if (loading is not null)
        {
            await TryAsync(async () => await (await loading).DisposeAsync());
        }

        self?.Dispose();

        GC.SuppressFinalize(this);
    }

    /// <summary>Fetches the script while there is nothing to lose yet: the first change is guarded at once.</summary>
    /// <param name="firstRender">Whether the editor has just opened.</param>
    /// <returns>A task.</returns>
    protected override Task OnAfterRenderAsync(bool firstRender) => firstRender ? TryAsync(LoadAsync) : Task.CompletedTask;

    private static bool IsForcedSignOut(Uri to, bool byLink) => !byLink && to.AbsolutePath == SignOutPath;

    private static async Task TryAsync(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException or InvalidOperationException)
        {
            // The browser is gone, or does not ask.
        }
    }

    private async Task OnLeavingPageAsync(LocationChangingContext context)
    {
        var to = Navigation.ToAbsoluteUri(context.TargetLocation);
        if (GoesUnasked(new Uri(Navigation.Uri), to, context.IsNavigationIntercepted))
        {
            if (IsForcedSignOut(to, context.IsNavigationIntercepted))
            {
                await TellBrowserAsync(false);      // it loads the page anew, and the browser would ask
            }

            return;
        }

        if (await AskAsync(context.CancellationToken))
        {
            await TellBrowserAsync(false);
        }
        else
        {
            context.PreventNavigation();
        }
    }

    private async Task<bool> AskAsync(CancellationToken cancellation)
    {
        Answer(false);      // an older question that is still open
        var mine = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        question = mine;
        StateHasChanged();
        await using var overtaken = cancellation.Register(() => mine.TrySetResult(false));
        var leave = await mine.Task;
        if (ReferenceEquals(question, mine))
        {
            question = null;
            StateHasChanged();
        }

        return leave;
    }

    private void Answer(bool leave) => question?.TrySetResult(leave);

    /// <summary>The script; a fetch that failed is tried again.</summary>
    private Task<IJSObjectReference> LoadAsync()
    {
        if (loading is null || loading.IsFaulted || loading.IsCanceled)
        {
            loading = JS.InvokeAsync<IJSObjectReference>("import", "/js/leave-guard.js").AsTask();
        }

        return loading;
    }

    private Task TellBrowserAsync(bool hold) => TryAsync(async () =>
    {
        var module = await LoadAsync();
        if (hold)
        {
            self ??= DotNetObjectReference.Create(this);
            await module.InvokeVoidAsync("hold", self);
        }
        else
        {
            await module.InvokeVoidAsync("letGo");
        }
    });
}
