// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>A HEIC converter that answers with a fixed JPEG, optionally only once the test lets it.</summary>
internal sealed class HeldConverter(byte[] jpeg, bool held = false) : ICapturePhotoConverter
{
    private readonly TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when a conversion has started.</summary>
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Release() => release.TrySetResult();

    public async Task<byte[]> ToJpegAsync(byte[] heic, CancellationToken ct)
    {
        Entered.TrySetResult();
        if (held)
        {
            await release.Task.WaitAsync(ct);
        }

        return jpeg;
    }

    /// <summary>The start of a HEIC file that declares one image of the given size; enough for the size check.</summary>
    public static byte[] Heic(uint width, uint height)
    {
        var box = new byte[20];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(box, 20);
        "ispe"u8.CopyTo(box.AsSpan(4));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(box.AsSpan(12), width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(box.AsSpan(16), height);
        return [0, 0, 0, 24, .. "ftypheic"u8, 0, 0, 0, 0, .. "mif1heic"u8, .. box];
    }
}
