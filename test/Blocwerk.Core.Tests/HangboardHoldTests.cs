// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.State;
using Microsoft.JSInterop;
using Xunit;

namespace Blocwerk.Core.Tests;

/// <summary>
/// An unsaved hangboard session holds the deploy and the page's own reload, and always lets go again: saved, thrown away,
/// left, or forgotten.
/// </summary>
public class HangboardHoldTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task WhileSomethingIsUnsaved_ItHoldsTheDeployAndTheReload()
    {
        var registry = new EditActivityRegistry();
        using var activity = new CircuitEditActivity(registry);
        var js = new GuardCalls();
        using var hold = new HangboardHold(activity, js);

        await hold.SyncAsync(unsaved: false);
        Assert.False(registry.IsBusy());
        Assert.Empty(js.Calls);

        await hold.SyncAsync(unsaved: true);
        await hold.SyncAsync(unsaved: true);
        Assert.Equal(EditKind.Hangboard, Assert.Single(registry.Snapshot()).EditKind);
        Assert.Equal(["bwEditGuard.holdFor", "bwEditGuard.holdFor"], js.Calls);
    }

    [Fact]
    public async Task SavedOrThrownAway_ItLetsGo()
    {
        var registry = new EditActivityRegistry();
        using var activity = new CircuitEditActivity(registry);
        var js = new GuardCalls();
        using var hold = new HangboardHold(activity, js);

        await hold.SyncAsync(unsaved: true);
        await hold.SyncAsync(unsaved: false);

        Assert.False(registry.IsBusy());
        Assert.Equal("bwEditGuard.letGo", js.Calls[^1]);
    }

    [Fact]
    public async Task ThePageLeft_ItLetsGo_AndALateTapTakesNothingAgain()
    {
        var registry = new EditActivityRegistry();
        using var activity = new CircuitEditActivity(registry);
        var js = new GuardCalls();
        var hold = new HangboardHold(activity, js);

        await hold.SyncAsync(unsaved: true);
        hold.Dispose();
        Assert.False(registry.IsBusy());
        Assert.Equal("bwEditGuard.letGo", js.Calls[^1]);

        await hold.SyncAsync(unsaved: true);
        Assert.False(registry.IsBusy());
    }

    [Fact]
    public async Task ABrowserThatIsGone_DoesNotKeepTheDeploy()
    {
        var registry = new EditActivityRegistry();
        using var activity = new CircuitEditActivity(registry);
        var hold = new HangboardHold(activity, new GuardCalls { Gone = true });

        await hold.SyncAsync(unsaved: true);
        hold.Dispose();

        Assert.False(registry.IsBusy());
    }

    [Fact]
    public async Task AForgottenPage_LetsGoAfterItsLimit_AndEachStartOrStopCountsAfresh()
    {
        var registry = new EditActivityRegistry();
        using var activity = new CircuitEditActivity(registry);
        using var hold = new HangboardHold(activity, new GuardCalls());

        await hold.SyncAsync(unsaved: true, Now);
        var stopped = Now + TimeSpan.FromMinutes(20);
        await hold.SyncAsync(unsaved: true, stopped);
        activity.Touch(stopped + TimeSpan.FromMinutes(12));
        activity.Touch(stopped + TimeSpan.FromMinutes(24));

        // The socket is alive all along; only a person counts.
        Assert.True(registry.IsBusy(stopped + TimeSpan.FromMinutes(29)));
        Assert.False(registry.IsBusy(stopped + HangboardHold.Limit));
    }

    private sealed class GuardCalls : IJSRuntime
    {
        public List<string> Calls { get; } = [];

        public bool Gone { get; init; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Calls.Add(identifier);
            return Gone ? throw new JSDisconnectedException("gone") : ValueTask.FromResult<TValue>(default!);
        }
    }
}
