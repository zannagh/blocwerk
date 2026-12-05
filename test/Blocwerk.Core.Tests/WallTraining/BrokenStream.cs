// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>A download target whose connection breaks at the first byte.</summary>
internal sealed class BrokenStream : MemoryStream
{
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
        throw new IOException("The connection broke.");

    public override void Write(byte[] buffer, int offset, int count) => throw new IOException("The connection broke.");
}
