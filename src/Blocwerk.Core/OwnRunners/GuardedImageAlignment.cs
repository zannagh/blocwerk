// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.OwnRunners;

/// <summary>The last line before the server's own photo alignment: refused for a wall that only uses its own runners.</summary>
public sealed class GuardedImageAlignment(IImageAlignmentService inner, OwnRunnersOnlyGate gate) : IImageAlignmentService
{
    public Task<Homography?> AlignAsync(byte[] baseImage, byte[] imageToAlign)
    {
        gate.EnsureServerMayInScope();
        return inner.AlignAsync(baseImage, imageToAlign);
    }

    public Task<Homography?> AlignNormalizedAsync(byte[] baseImage, byte[] imageToAlign)
    {
        gate.EnsureServerMayInScope();
        return inner.AlignNormalizedAsync(baseImage, imageToAlign);
    }
}
