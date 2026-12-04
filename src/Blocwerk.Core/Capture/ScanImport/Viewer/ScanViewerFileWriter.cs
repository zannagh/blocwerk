// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Capture.ScanImport.Viewer;

/// <summary>
/// Copies the viewer folder's files into the capture store, streamed and hashed on the way (never held whole), and
/// remembers each one, so an import that fails can take back every file it wrote (<see cref="DeleteWritten"/>).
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
    /// <param name="maxBytes">The most it may hold; a file that grew past it since the check is refused.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The row.</returns>
    public async Task<WallScanFile> WriteAsync(string relative, WallScanFileKind kind, string contentType, long maxBytes, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long size = 0;
        await using var source = File.OpenRead(folder.Resolve(relative));
        var stored = await files.SaveWithAsync(
            Path.GetExtension(relative),
            async (target, token) =>
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer, token)) > 0)
                {
                    size += read;
                    ScanViewerFolder.Require(size <= maxBytes, $"{relative} is larger than {maxBytes} bytes");
                    hash.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), token);
                }
            },
            ct);
        written.Add(stored);
        return new WallScanFile
        {
            Kind = kind,
            StoredPath = stored,
            ContentType = contentType,
            SizeBytes = size,
            Sha256 = hash.GetHashAndReset(),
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
