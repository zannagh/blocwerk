// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>A download target that takes bytes only once the test lets it: a slow connection.</summary>
internal sealed class HeldWriteStream : MemoryStream
{
    private readonly TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when the first write has started.</summary>
    public TaskCompletionSource Writing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Release() => release.TrySetResult();

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Writing.TrySetResult();
        await release.Task.WaitAsync(cancellationToken);
        await base.WriteAsync(buffer, cancellationToken);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        Writing.TrySetResult();
        release.Task.Wait(TimeSpan.FromSeconds(60));
        base.Write(buffer, offset, count);
    }
}
