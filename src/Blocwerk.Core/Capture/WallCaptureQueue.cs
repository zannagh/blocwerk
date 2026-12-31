using System.Threading.Channels;

using Blocwerk.Core.Jobs.Priority;
namespace Blocwerk.Core.Capture;

/// <summary>
/// The in-process queue of captures waiting for the worker. In memory on purpose: the app runs as a
/// SINGLE instance, and the database row is the durable truth — on start the worker re-enqueues every
/// capture a previous process left queued or in flight, so nothing is lost with this channel.
/// </summary>
public sealed class WallCaptureQueue
{
    private readonly Channel<Guid> channel = Channel.CreateUnbounded<Guid>(
        new UnboundedChannelOptions { SingleReader = true });

    /// <summary>When each id was put in line, and by whom.</summary>
    public WorkTickets Tickets { get; } = new();

    public void Enqueue(Guid captureId, Guid? askedBy = null)
    {
        Tickets.Put(captureId, askedBy);
        channel.Writer.TryWrite(captureId);
    }

    public ValueTask<Guid> DequeueAsync(CancellationToken ct) => channel.Reader.ReadAsync(ct);

    /// <summary>The next waiting id, if there is one.</summary>
    public (bool Found, Guid Id) TryDequeue() => (channel.Reader.TryRead(out var id), id);
}
