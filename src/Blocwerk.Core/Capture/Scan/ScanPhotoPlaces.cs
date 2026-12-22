// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// Takes the place out of a scan's stored photos (<see cref="PhotoPlaceEraser"/>): when the scan is committed, and for scans
/// stored before that when a runner asks for the files. The names and sizes stay; the hashes of the changed photos do not, so
/// a runner is given the hash of what is stored, not the manifest's. A photo that cannot be read stays as uploaded, and
/// <see cref="ForRunnerAsync"/> refuses the scan's files.
/// </summary>
internal static class ScanPhotoPlaces
{
    /// <summary>Erases the place from the stored photos among <paramref name="listed"/>, as far as they can be read.</summary>
    /// <param name="storage">The scan's files.</param>
    /// <param name="scanId">The scan.</param>
    /// <param name="listed">The files the manifest lists.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task.</returns>
    public static async Task EraseAsync(ScanStorage storage, Guid scanId, IEnumerable<ScanFileEntry> listed, CancellationToken ct)
    {
        foreach (var file in Photos(listed))
        {
            await EraseAsync(storage, scanId, file, ct);
        }
    }

    /// <summary>The same before a runner gets the files; one photo that cannot be read stops it.</summary>
    /// <param name="storage">The scan's files.</param>
    /// <param name="scanId">The scan.</param>
    /// <param name="listed">The files the manifest lists.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The SHA-256 of every stored photo as it is now, by name.</returns>
    /// <exception cref="ScanPhotoUnreadableException">A photo may still name a place.</exception>
    public static async Task<IReadOnlyDictionary<string, string>> ForRunnerAsync(
        ScanStorage storage, Guid scanId, IEnumerable<ScanFileEntry> listed, CancellationToken ct)
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (index, file) in Photos(listed).Index())
        {
            if (await EraseAsync(storage, scanId, file, ct) is not { } photo)
            {
                continue; // Not there in its size: its own route says so, and sends nothing.
            }

            if (photo.Result == PhotoPlaceResult.Unreadable)
            {
                throw new ScanPhotoUnreadableException(index + 1, file.Name!);
            }

            hashes[file.Name!] = Convert.ToHexStringLower(SHA256.HashData(photo.Bytes));
        }

        return hashes;
    }

    private static IEnumerable<ScanFileEntry> Photos(IEnumerable<ScanFileEntry> listed) =>
        listed.Where(f => ScanFileNames.KindOf(f.Name) == ScanFileKind.Photo);

    private static async Task<(PhotoPlaceResult Result, byte[] Bytes)?> EraseAsync(
        ScanStorage storage, Guid scanId, ScanFileEntry file, CancellationToken ct)
    {
        if (!storage.HasFolder || !storage.Has(scanId, file.Name!, file.Bytes ?? 0))
        {
            return null;
        }

        var path = storage.FilePath(scanId, file.Name!);
        var bytes = await File.ReadAllBytesAsync(path, ct);
        var result = PhotoPlaceEraser.Erase(bytes);
        if (result == PhotoPlaceResult.Erased)
        {
            await ReplaceAsync(path, bytes, ct);
        }

        return (result, bytes);
    }

    /// <summary>Written beside the photo, then moved: a reader sees the old file or the new one, never half of it.</summary>
    private static async Task ReplaceAsync(string path, byte[] bytes, CancellationToken ct)
    {
        var clean = $"{path}.{Guid.NewGuid():N}.clean";
        try
        {
            await File.WriteAllBytesAsync(clean, bytes, ct);
            File.Move(clean, path, overwrite: true);
        }
        finally
        {
            File.Delete(clean); // Gone already after the move.
        }
    }
}
