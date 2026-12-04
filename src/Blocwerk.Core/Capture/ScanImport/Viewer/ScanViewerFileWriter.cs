// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Capture.ScanImport.Viewer;

/// <summary>
/// Copies the viewer folder's files into the capture store, hashed as they are written, and remembers each one, so an
/// import that fails can take back every file it wrote (<see cref="DeleteWritten"/>).
/// </summary>
/// <param name="folder">The checked viewer folder.</param>
/// <param name="files">The capture store.</param>
internal sealed class ScanViewerFileWriter(ScanViewerFolder folder, ICaptureFileStore files)
{
    private readonly List<string> written = [];

    /// <summary>Stores the file at <paramref name="relative"/> and returns its row, not yet given an owner.</summary>
    /// <param name="relative">The file's path under the viewer folder.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="contentType">How it is served.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The row.</returns>
    public async Task<WallScanFile> WriteAsync(string relative, WallScanFileKind kind, string contentType, CancellationToken ct)
    {
        var bytes = await File.ReadAllBytesAsync(folder.Resolve(relative), ct);
        var stored = await files.SaveAsync(bytes, Path.GetExtension(relative), ct);
        written.Add(stored);
        return new WallScanFile
        {
            Kind = kind,
            StoredPath = stored,
            ContentType = contentType,
            SizeBytes = bytes.Length,
            Sha256 = ContentHash.Of(bytes),
        };
    }

    /// <summary>Deletes every file this writer stored.</summary>
    public void DeleteWritten()
    {
        foreach (var name in written)
        {
            files.Delete(name);
        }

        written.Clear();
    }
}
