// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Microsoft.AspNetCore.SignalR;

namespace Blocwerk.Web.Access;

/// <summary>
/// Applies <see cref="AnonymousCircuitCaps"/> while the instance runs public walls: a caller with nothing (nobody signed in,
/// no kiosk tablet, no visit link) takes from the start rate on every circuit start and resume, whatever the page, and a
/// circuit they start on a share or public wall page is held to the live caps. Over a limit the call is refused before the circuit
/// starts. Signed-in callers, kiosk tablets and visit links are never limited, and with the switch off nothing is.
/// </summary>
/// <remarks>
/// The page is the circuit start's second argument (<c>uri</c>). A circuit that starts on another page and navigates to a
/// share page later is not held to the live caps, but its start took from the start rate.
/// </remarks>
/// <param name="caps">The caps.</param>
/// <param name="publicWalls">The instance switch.</param>
public sealed class AnonymousCircuitCapFilter(AnonymousCircuitCaps caps, PublicWallsSwitch publicWalls) : IHubFilter
{
    /// <summary>The hub method that starts a circuit; its second argument is the page.</summary>
    public const string StartCircuit = "StartCircuit";

    /// <summary>The hub method that resumes a paused circuit.</summary>
    public const string ResumeCircuit = "ResumeCircuit";

    /// <inheritdoc />
    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var connection = invocationContext.Context;
        var method = invocationContext.HubMethodName;
        var http = connection.GetHttpContext();
        if (method is not (StartCircuit or ResumeCircuit) || http is null || !publicWalls.Enabled || !await IsStrangerAsync(http))
        {
            return await next(invocationContext);
        }

        var address = http.Connection.RemoteIpAddress;
        var held = method == StartCircuit && (IsSharePage(invocationContext.HubMethodArguments)
            || await IsPublicPageAsync(http, invocationContext.HubMethodArguments));

        // The live caps first: a share start they refuse spends none of the address's starts. A place is given back
        // only by the call that took it: a second start on a connection already counted keeps its live circuit counted.
        var took = false;
        if (held && !caps.TryEnter(connection.ConnectionId, address, out took))
        {
            throw Refused();
        }

        if (!caps.TryStart(address))
        {
            if (took)
            {
                caps.Leave(connection.ConnectionId);
            }

            throw Refused();
        }

        try
        {
            return await next(invocationContext);
        }
        catch when (took)
        {
            caps.Leave(connection.ConnectionId);
            throw;
        }
    }

    private static async Task<bool> IsPublicPageAsync(HttpContext http, IReadOnlyList<object?> arguments)
    {
        if (arguments.Count < 2 || arguments[1] is not string page || !Uri.TryCreate(page, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https") || !PublicWallRedirect.TryLiveWall(uri.AbsolutePath, out var wallId))
        {
            return false;
        }

        // The shared set (one query every few seconds for everybody), so a refused start costs no query. Not known yet: held.
        var services = http.RequestServices;
        return await services.GetRequiredService<Endpoints.PublicWallSet>()
            .ContainsAsync(services.GetRequiredService<PublicOnlyDbContextFactory>(), wallId) is not false;
    }

    private static HubException Refused() => new("Too many open pages from this address. Close some and reload.");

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

    /// <summary>True when a circuit started with <paramref name="arguments"/> is on a share or public wall page.</summary>
    /// <param name="arguments">The start's arguments: base address, page, components, state.</param>
    /// <returns>Whether the page is a share page.</returns>
    public static bool IsSharePage(IReadOnlyList<object?> arguments) =>
        arguments.Count > 1 && arguments[1] is string page && Uri.TryCreate(page, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https"
        && AnonymousReadRoutes.IsSharePage(new PathString(uri.AbsolutePath));

    /// <summary>True for a caller with nothing: nobody signed in, no kiosk tablet, no visit link.</summary>
    /// <param name="http">The connection's request.</param>
    /// <returns>Whether the caller is a stranger.</returns>
    public static async Task<bool> IsStrangerAsync(HttpContext http)
    {
        if (http.User.Identity?.IsAuthenticated == true)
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
}
