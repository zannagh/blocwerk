// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Microsoft.AspNetCore.SignalR;

namespace Blocwerk.Web.Access;

/// <summary>
/// Holds a circuit connection of a caller with nothing to <see cref="AnonymousCircuitCaps"/>: over a cap the connection
/// is refused before any circuit starts on it (the page then shows its reconnect notice and the caller reloads later).
/// A signed-in caller, a kiosk tablet and a visit-link session are never counted.
/// </summary>
/// <param name="caps">The caps.</param>
public sealed class AnonymousCircuitCapFilter(AnonymousCircuitCaps caps) : IHubFilter
{
    /// <inheritdoc />
    public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        var http = context.Context.GetHttpContext();
        if (http is not null && await IsAnonymousAsync(http)
            && !caps.TryEnter(context.Context.ConnectionId, http.Connection.RemoteIpAddress))
        {
            throw new HubException("Too many open pages from this address. Close some and reload.");
        }

        await next(context);
    }

    /// <inheritdoc />
    public async Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception, Func<HubLifetimeContext, Exception?, Task> next)
    {
        try
        {
            await next(context, exception);
        }
        finally
        {
            caps.Leave(context.Context.ConnectionId);
        }
    }

    private static async Task<bool> IsAnonymousAsync(HttpContext http)
    {
        if (http.User.Identity?.IsAuthenticated == true)
        {
            return false;
        }

        if (http.RequestServices.GetService<IKioskContext>() is not { } kiosk)
        {
            return true;
        }

        await kiosk.InitializeAsync();
        return !kiosk.IsKiosk && kiosk.VisitorExpiresAt is null;
    }
}
