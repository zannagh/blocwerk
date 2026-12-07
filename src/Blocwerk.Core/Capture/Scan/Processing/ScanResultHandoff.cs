// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Threading.Channels;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// Scan jobs whose result was delivered, waiting to be imported (<see cref="ScanResultImportWorker"/>). In memory: a restart
/// loses the offers; the sweep then marks such a scan failed, its result kept, and Retry imports it.
/// </summary>
public sealed class ScanResultHandoff
{
    private readonly Channel<Guid> jobs = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });

    /// <summary>Asks for the job's result to be imported.</summary>
    public void Offer(Guid jobId) => jobs.Writer.TryWrite(jobId);

    /// <summary>The offered jobs, in order.</summary>
    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct) => jobs.Reader.ReadAllAsync(ct);
}
