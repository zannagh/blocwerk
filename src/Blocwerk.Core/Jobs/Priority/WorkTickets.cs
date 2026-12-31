// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;

namespace Blocwerk.Core.Jobs.Priority;

/// <summary>When each id of an in-memory queue was put in line, and by whom: the worker orders by it and works in their name.</summary>
public sealed class WorkTickets
{
    private readonly ConcurrentDictionary<Guid, WorkTicket> tickets = new();

    /// <summary>
    /// Notes that <paramref name="id"/> was put in line now. Without an asker the one of the flow counts, else the one noted for
    /// the id before (the app putting its own work back).
    /// </summary>
    public void Put(Guid id, Guid? askedBy)
    {
        var asker = askedBy ?? JobAsker.Current;
        tickets.AddOrUpdate(
            id,
            _ => new WorkTicket(DateTimeOffset.UtcNow, asker),
            (_, before) => new WorkTicket(DateTimeOffset.UtcNow, asker ?? before.AskedBy));
    }

    /// <summary>The id's ticket; one that was never put is as of now.</summary>
    public WorkTicket Of(Guid id) => tickets.TryGetValue(id, out var ticket) ? ticket : new WorkTicket(DateTimeOffset.UtcNow, null);
}
