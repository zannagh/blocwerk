// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Blocwerk.Web.Access;

/// <summary>
/// Counts a public guest's page reads in the static pages' per-address bucket (<see cref="PublicPageBucket"/>), signed in
/// or not. A circuit has no request per event, so the address is kept from the one that made this scope: as a circuit
/// handler it is built when the circuit is, while the connection's request is still there.
/// </summary>
/// <param name="requests">The request in progress when the scope starts.</param>
/// <param name="bucket">The per-address bucket.</param>
public sealed class CircuitGuestReadBudget(IHttpContextAccessor requests, PublicPageBucket bucket) : CircuitHandler, IGuestReadBudget
{
    private readonly System.Net.IPAddress? address = requests.HttpContext?.Connection.RemoteIpAddress;

    /// <inheritdoc />
    public bool TryTake() => bucket.TryAcquire(address);
}
