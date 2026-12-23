// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.JSInterop;

namespace Blocwerk.Web.State;

/// <summary>
/// Protects what a hangboard page has not saved: the running stopwatch, and a finished set until its save has arrived. They
/// live only in the circuit, so a deploy or a page reload loses them, and somebody who hangs does not touch the page. While
/// there is something to lose (not in a rest, when every set is saved), an edit lease holds the deploy and <c>bwEditGuard</c> the page's own reload.
/// </summary>
/// <remarks>
/// A forgotten page lets go by itself <see cref="Limit"/> after the last start or stop: the lease by
/// <see cref="EditActivityPolicy"/> (each tap in the page counts too), the browser by its own clock, so also when the
/// circuit is gone and nobody can tell it any more.
/// </remarks>
public sealed class HangboardHold(CircuitEditActivity activity, IJSRuntime js) : IDisposable
{
    /// <summary>The key the browser's guard knows this hold by.</summary>
    public const string GuardKey = "hangboard";

    /// <summary>How long after the last start or stop the browser still holds its reload.</summary>
    public static readonly TimeSpan Limit = EditActivityPolicy.InactivityTimeToLive;

    private IDisposable? lease;
    private bool disposed;

    /// <summary>Call after each start, stop, save and discard: holds, afresh, while something is unsaved, else lets go.</summary>
    /// <param name="unsaved">Whether a stopwatch runs or a finished set is not saved yet.</param>
    /// <param name="nowOverride">The time, for tests.</param>
    /// <returns>When the browser has been told.</returns>
    public async Task SyncAsync(bool unsaved, DateTimeOffset? nowOverride = null)
    {
        var held = lease is not null;
        lease?.Dispose();
        lease = null;
        if (unsaved && !disposed)
        {
            lease = activity.BeginHangboard(userId: null, nowOverride);
            await TellAsync("bwEditGuard.holdFor", GuardKey, Limit.TotalMilliseconds, activity.PresenceReference);
        }
        else if (held)
        {
            await TellAsync("bwEditGuard.letGo", GuardKey);
        }
    }

    /// <summary>The page was left, inside the app or by a full load.</summary>
    public void Dispose()
    {
        disposed = true;
        _ = SyncAsync(unsaved: false);
    }

    private async Task TellAsync(string method, params object?[] args)
    {
        try
        {
            await js.InvokeVoidAsync(method, args);
        }
        catch (Exception)
        {
            // The circuit is going away: the browser's own clock ends its hold.
        }
    }
}
