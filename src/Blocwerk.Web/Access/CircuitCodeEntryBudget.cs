// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Blocwerk.Web.Access;

/// <summary>
/// Counts the codes entered on a page in the per-address bucket (<see cref="CodeEntryBucket"/>). A circuit has no request
/// per event, so the address is kept from the one that made this scope, as <see cref="CircuitGuestReadBudget"/> does.
/// </summary>
/// <param name="requests">The request in progress when the scope starts.</param>
/// <param name="bucket">The per-address bucket.</param>
/// <param name="logger">The log, for an alert.</param>
public sealed class CircuitCodeEntryBudget(IHttpContextAccessor requests, CodeEntryBucket bucket, ILogger<CircuitCodeEntryBudget> logger)
    : CircuitHandler
{
    private readonly System.Net.IPAddress? address = requests.HttpContext?.Connection.RemoteIpAddress;

    /// <summary>Takes one entry; false when this address has none left for now.</summary>
    /// <returns>Whether the code may be checked.</returns>
    public bool TryTake()
    {
        if (bucket.TryAcquire(address))
        {
            return true;
        }

        LimitNotice.Reached(logger, "codes from one network");
        return false;
    }
}
