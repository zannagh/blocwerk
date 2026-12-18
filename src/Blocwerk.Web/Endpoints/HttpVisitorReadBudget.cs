// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Public;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// The visitor read budget of the request in progress: its address's bucket in <see cref="AnonymousReadRateLimiter"/>,
/// the same one the wall's asset routes count in. A kiosk tablet or a visitor-link cookie is not counted on its own wall
/// (<see cref="OwnWallId"/>) and is on every other one; with no request (a circuit, a background job) nothing is. A
/// request is counted once.
/// </summary>
/// <param name="requests">The request in progress.</param>
public sealed class HttpVisitorReadBudget(IHttpContextAccessor requests) : IVisitorReadBudget
{
    private static readonly object Taken = new();

    /// <inheritdoc />
    public Guid? OwnWallId => requests.HttpContext is { } http
        ? KioskViewing.ViewableWallId(http.RequestServices.GetService<IKioskContext>())
        : null;

    /// <inheritdoc />
    public bool TryTake()
    {
        if (requests.HttpContext is not { } http || http.RequestServices.GetService<AnonymousReadRateLimiter>() is not { } limiter)
        {
            return true;
        }

        // One request is one read, however often it asks the visitor's path (a clip's file asks twice).
        if (http.Items.TryGetValue(Taken, out var taken) && taken is bool answer)
        {
            return answer;
        }

        var granted = limiter.TryAcquire(http.Connection.RemoteIpAddress);
        http.Items[Taken] = granted;
        return granted;
    }
}
