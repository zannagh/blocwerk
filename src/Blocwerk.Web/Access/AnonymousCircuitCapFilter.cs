// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Microsoft.AspNetCore.SignalR;

namespace Blocwerk.Web.Access;

/// <summary>
/// Holds the circuits a caller with nothing starts on a share page to <see cref="AnonymousCircuitCaps"/>, while the
/// instance runs public walls: over a cap the circuit is refused before it starts (the page shows its reconnect notice).
/// Every other circuit is never counted: a signed-in caller's, a kiosk tablet's, a visit link's, one on any other page
/// (help, privacy, the landing page, whose layout runs on a circuit too), and every circuit while the switch is off.
/// </summary>
/// <remarks>
/// The page is read from the circuit's start (<see cref="StartCircuit"/>), the one call that names it. A circuit that
/// starts on another page and later navigates to a share page is not counted; its start was already bounded.
/// </remarks>
/// <param name="caps">The caps.</param>
/// <param name="publicWalls">The instance switch.</param>
public sealed class AnonymousCircuitCapFilter(AnonymousCircuitCaps caps, PublicWallsSwitch publicWalls) : IHubFilter
{
    /// <summary>The hub method that starts a circuit; its arguments name the page.</summary>
    public const string StartCircuit = "StartCircuit";

    /// <inheritdoc />
    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var connection = invocationContext.Context;
        var http = connection.GetHttpContext();
        var counted = invocationContext.HubMethodName == StartCircuit && http is not null
            && await CountsAsync(publicWalls, http, invocationContext.HubMethodArguments);
        if (counted && !caps.TryEnter(connection.ConnectionId, http!.Connection.RemoteIpAddress))
        {
            throw new HubException("Too many open pages from this address. Close some and reload.");
        }

        try
        {
            return await next(invocationContext);
        }
        catch when (counted)
        {
            caps.Leave(connection.ConnectionId);
            throw;
        }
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

    /// <summary>True when a circuit started with <paramref name="arguments"/> is one the caps hold.</summary>
    /// <param name="publicWalls">The instance switch.</param>
    /// <param name="http">The connection's request.</param>
    /// <param name="arguments">The start's arguments, one of which is the page's address.</param>
    /// <returns>Whether to count the circuit.</returns>
    public static async Task<bool> CountsAsync(PublicWallsSwitch publicWalls, HttpContext http, IReadOnlyList<object?> arguments)
    {
        if (!publicWalls.Enabled || http.User.Identity?.IsAuthenticated == true || !StartsOnASharePage(arguments))
        {
            return false;
        }

        if (http.RequestServices?.GetService<IKioskContext>() is not { } kiosk)
        {
            return true;
        }

        await kiosk.InitializeAsync();
        return !kiosk.IsKiosk && kiosk.VisitorExpiresAt is null;
    }

    // The page is the last absolute address among the start's arguments (the first is the app's base address).
    private static bool StartsOnASharePage(IReadOnlyList<object?> arguments) =>
        arguments.OfType<string>().LastOrDefault(a => Uri.TryCreate(a, UriKind.Absolute, out _)) is { } page
        && AnonymousReadRoutes.IsSharePage(new PathString(new Uri(page).AbsolutePath));
}
