// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// Takes the place out of a scan's stored photos (<see cref="PhotoPlaceEraser"/>): when the scan is committed, and for scans
/// stored before that when a runner asks for the files. The names and sizes stay; the hashes of the changed photos do not, so
/// a runner is given the hash of what is stored, not the manifest's.
/// </summary>
internal static class ScanPhotoPlaces
{
    /// <summary>Erases the place from the stored photos among <paramref name="listed"/>.</summary>
    /// <param name="storage">The scan's files.</param>
    /// <param name="scanId">The scan.</param>
    /// <param name="listed">The files the manifest lists.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The SHA-256 of every stored photo as it is now, by name.</returns>
    public static async Task<IReadOnlyDictionary<string, string>> EraseAsync(
        ScanStorage storage, Guid scanId, IEnumerable<ScanFileEntry> listed, CancellationToken ct)
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in listed.Where(f => ScanFileNames.KindOf(f.Name) == ScanFileKind.Photo))
        {
            if (!storage.HasFolder || !storage.Has(scanId, file.Name!, file.Bytes ?? 0))
            {
                continue;
            }

            var path = storage.FilePath(scanId, file.Name!);
            var bytes = await File.ReadAllBytesAsync(path, ct);
            if (PhotoPlaceEraser.Erase(bytes))
            {
                // Beside the photo, then moved: a reader sees the old file or the new one, never half of it.
                var clean = $"{path}.{Guid.NewGuid():N}.clean";
                await File.WriteAllBytesAsync(clean, bytes, ct);
                File.Move(clean, path, overwrite: true);
            }

            hashes[file.Name!] = Convert.ToHexStringLower(SHA256.HashData(bytes));
        }

        return hashes;
    }
}
