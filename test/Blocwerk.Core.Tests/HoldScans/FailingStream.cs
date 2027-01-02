// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.HoldScans;

/// <summary>Gives a few bytes and then fails as a full disk does.</summary>
public sealed class FailingStream : MemoryStream
{
    private bool given;

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (given)
        {
            throw new IOException("There is not enough space on the disk.");
        }

        given = true;
        buffer.Span[0] = 42;
        return ValueTask.FromResult(1);
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void CopyTo(Stream destination, int bufferSize) => throw new IOException("There is not enough space on the disk.");

    public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken) =>
        CopyOnceAsync(destination, cancellationToken);

    private async Task CopyOnceAsync(Stream destination, CancellationToken ct)
    {
        await destination.WriteAsync(new byte[] { 42 }, ct);
        throw new IOException("There is not enough space on the disk.");
    }
}
