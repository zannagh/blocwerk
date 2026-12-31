// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.OwnRunners;

/// <summary>The last line before the server's own texture matching: refused for a wall that only uses its own runners.</summary>
public sealed class GuardedPhotoTextureMatcher(IPhotoTextureMatcher inner, OwnRunnersOnlyGate gate) : IPhotoTextureMatcher
{
    public IPhotoTextureSession OpenPhoto(byte[] encodedPhoto)
    {
        gate.EnsureServerMayInScope();
        return inner.OpenPhoto(encodedPhoto);
    }
}
