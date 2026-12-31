// <copyright file="WallRefreshQueue.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Jobs.Priority;
using System.Threading.Channels;

namespace Blocwerk.Core.Refresh;

/// <summary>Refreshes waiting for the worker. In memory; the row status is the durable truth.</summary>
public sealed class WallRefreshQueue
{
    private readonly Channel<Guid> channel = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });

    /// <summary>When each id was put in line, and by whom.</summary>
    public WorkTickets Tickets { get; } = new();

    public void Enqueue(Guid refreshId, Guid? askedBy = null)
    {
        Tickets.Put(refreshId, askedBy);
        channel.Writer.TryWrite(refreshId);
    }

    public ValueTask<Guid> DequeueAsync(CancellationToken ct) => channel.Reader.ReadAsync(ct);

    /// <summary>The next waiting id, if there is one.</summary>
    public (bool Found, Guid Id) TryDequeue() => (channel.Reader.TryRead(out var id), id);
}
