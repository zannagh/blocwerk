// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Recognition.Remote;

/// <summary>Closes a <see cref="RecognitionPhotoScope"/>: the photo of the enclosing scope applies again.</summary>
internal sealed class RecognitionPhotoScopeHandle(string? previous) : IDisposable
{
    public void Dispose() => RecognitionPhotoScope.Ambient.Value = previous;
}
