// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Recognition.Remote;

namespace Blocwerk.Core.Recognition.Live;

/// <summary>
/// Outlines a photo in parts and shows each when it is there, while somebody can watch (<see cref="RecognitionPreviewScope"/>);
/// otherwise in one call, as ever. The queue does the same with its jobs (<see cref="QueuedHoldOutlineBatch"/>).
/// </summary>
internal static class LiveOutlines
{
    /// <summary>The parts to outline <paramref name="seeds"/> in, or null when nobody can watch or the seeds are not the holds shown.</summary>
    public static IReadOnlyList<int[]>? Plan(byte[] photo, IReadOnlyList<HoldSeed> seeds) =>
        RecognitionPreviewScope.Current?.Shows(seeds.Count) == true && ImagePixelLimit.ReadSize(photo) is { } size
            ? OutlineParts.Plan(seeds, size.Width, size.Height)
            : null;

    /// <summary>Outlines <paramref name="seeds"/> in the app.</summary>
    public static async Task<HoldOutlineBatchResult> OutlineAsync(
        IHoldOutlineBatch batch, byte[] photo, IReadOnlyList<HoldSeed> seeds, HoldOutlineBatchOptions options, CancellationToken ct)
    {
        if (batch is QueuedHoldOutlineBatch || Plan(photo, seeds) is not { } parts)
        {
            return await batch.OutlineAsync(photo, seeds, options, ct);
        }

        var outlines = new HoldOutlineResult[seeds.Count];
        var size = await OutlinePartsAsync(batch, photo, seeds, options, parts, outlines, ct);
        return new HoldOutlineBatchResult(size.Width, size.Height, outlines);
    }

    /// <summary>Outlines only <paramref name="parts"/>, one after the other, into <paramref name="outlines"/>; shows each when somebody can watch.</summary>
    /// <returns>The photo's size as the outliner sees it.</returns>
    public static async Task<(int Width, int Height)> OutlinePartsAsync(
        IHoldOutlineBatch batch,
        byte[] photo,
        IReadOnlyList<HoldSeed> seeds,
        HoldOutlineBatchOptions options,
        IReadOnlyList<int[]> parts,
        HoldOutlineResult[] outlines,
        CancellationToken ct)
    {
        var size = (Width: 0, Height: 0);
        foreach (var part in parts)
        {
            ct.ThrowIfCancellationRequested();
            var result = await batch.OutlineAsync(photo, [.. part.Select(i => seeds[i])], options, ct);
            size = (result.ImageWidth, result.ImageHeight);
            for (var k = 0; k < part.Length; k++)
            {
                outlines[part[k]] = result.Outlines[k];
            }

            RecognitionPreviewScope.Current?.Outlined(part, result.Outlines);
        }

        return size;
    }
}
