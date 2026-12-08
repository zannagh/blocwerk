// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text.Json;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// A pack of small files in one request: 8 bytes (big-endian) with the length of a JSON index, the index (one
/// <see cref="ScanPackEntry"/> per file, in the order of their bytes, back to back from offset 0), then the files' bytes.
/// Each file is checked as a one-file upload is (listed, its size and SHA-256 the manifest's), streamed to a file of
/// its own and placed with the others under one scan lock, so a pack costs a handful of queries instead of four a file.
/// A file the server holds already is read past; a file that does not match is named in a 422, the others are kept.
/// </summary>
public sealed partial class WallScanService
{
    public async Task<ScanPackResult> PutPackAsync(Guid wallId, Guid scanId, long? length, Stream body, CancellationToken ct)
    {
        var db = await OpenForUploaderAsync(wallId, ct);
        await using (db)
        {
            var capture = await db.WallCaptures.AsNoTracking()
                              .FirstOrDefaultAsync(c => c.Id == scanId && c.WallId == wallId && c.GeometryMode == WallCaptureGeometryMode.Device, ct)
                          ?? throw new ScanUploadException(ScanUploadException.NotFound, "There is no scan with this id on this wall.");
            await EnsureCreatorAsync(db, capture, ct);
            if (capture.Status != WallCaptureStatus.Draft)
            {
                return await CommittedPackAsync(scanId, body, ct);
            }

            // Under a key of its own, so retention sees the scan busy while a pack streams.
            var packId = Guid.NewGuid();
            return await FileLocks.RunAsync(
                (scanId, $"pack:{packId:N}"), () => TakePackAsync(db, scanId, packId, length, body, ct), ct);
        }
    }

    private async Task<ScanPackResult> TakePackAsync(BlocwerkDbContext db, Guid scanId, Guid packId, long? length, Stream body, CancellationToken ct)
    {
        var (index, head) = await ReadIndexAsync(body, ct);
        var (version, files) = await PackFilesAsync(db, scanId, index, length - head, ct);
        var total = files.Sum(f => f.Bytes!.Value);
        var reserved = Interlocked.Add(ref bytesInFlight, total);
        var taken = new List<ScanFileEntry>();
        try
        {
            EnsureSpace(reserved);
            var (held, problems) = await ReceivePackAsync(scanId, packId, files, body, taken, ct);
            await EnsureEndedAsync(body, ct);
            await CaptureImportLocks.RunAsync(scanId, () => PlacePackAsync(db, scanId, packId, version, taken, ct), ct);
            return problems.Count == 0
                ? new ScanPackResult(scanId, [.. held, .. taken.Select(f => f.Name!)])
                : throw new ScanUploadException(ScanUploadException.Unprocessable, "Some files of the pack did not match the manifest.", problems);
        }
        finally
        {
            Interlocked.Add(ref bytesInFlight, -total);
            foreach (var file in files)
            {
                DeleteIfThere(storage.FilePath(scanId, file.Name!) + PackSuffix(packId));
            }
        }
    }

    /// <summary>
    /// A pack sent again after the commit (its answer was lost): answered from the folder like a re-sent single file,
    /// without reading the files' bytes; 409 when one of its files is not there (or retention is removing them).
    /// </summary>
    private async Task<ScanPackResult> CommittedPackAsync(Guid scanId, Stream body, CancellationToken ct)
    {
        var (index, _) = await ReadIndexAsync(body, ct);
        var names = new List<string>();
        foreach (var entry in index)
        {
            var name = entry.Name ?? string.Empty;
            if (Committed(scanId, name).Bytes != entry.Bytes)
            {
                throw new ScanUploadException(ScanUploadException.Conflict, "This scan is no longer taking files.");
            }

            names.Add(name);
        }

        return new ScanPackResult(scanId, names);
    }

    /// <summary>The body ends with the pack's last file, also when no Content-Length said how long it is.</summary>
    private static async Task EnsureEndedAsync(Stream body, CancellationToken ct)
    {
        if (await body.ReadAsync(new byte[1], ct) > 0)
        {
            throw new ScanUploadException(ScanUploadException.BadRequest, "The pack's body goes on after its last file.");
        }
    }

    private static string PackSuffix(Guid packId) => $".pack-{packId:N}";

    private static void DeleteIfThere(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>The index: its length (8 bytes, big-endian, at most <see cref="ScanPackageLimits.MaxPackIndexBytes"/>), then its JSON.</summary>
    private static async Task<(IReadOnlyList<ScanPackEntry> Index, long HeadBytes)> ReadIndexAsync(Stream body, CancellationToken ct)
    {
        var head = new byte[8];
        try
        {
            await body.ReadExactlyAsync(head, ct);
        }
        catch (EndOfStreamException)
        {
            throw new ScanUploadException(ScanUploadException.BadRequest, "A pack starts with the 8 bytes of its index's length.");
        }

        var length = BinaryPrimitives.ReadInt64BigEndian(head);
        if (length is <= 0 or > ScanPackageLimits.MaxPackIndexBytes)
        {
            throw new ScanUploadException(
                ScanUploadException.BadRequest, $"A pack starts with the length of its index (1 to {ScanPackageLimits.MaxPackIndexBytes} bytes).");
        }

        var json = new byte[length];
        try
        {
            await body.ReadExactlyAsync(json, ct);
            return (JsonSerializer.Deserialize<List<ScanPackEntry>>(json, CapturePackageFiles.Json) ?? [], 8 + length);
        }
        catch (Exception ex) when (ex is JsonException or EndOfStreamException)
        {
            throw new ScanUploadException(ScanUploadException.BadRequest, "The pack's index is cut off or not readable JSON.");
        }
    }

    /// <summary>The manifest's entries for the index, after checking the index itself: back to back, listed, small, each once.</summary>
    private static async Task<(long Version, List<ScanFileEntry> Files)> PackFilesAsync(
        BlocwerkDbContext db, Guid scanId, IReadOnlyList<ScanPackEntry> index, long? filesLength, CancellationToken ct)
    {
        var problems = new List<string>();
        if (index.Count is 0 or > ScanPackageLimits.MaxPackFiles)
        {
            problems.Add($"A pack carries 1 to {ScanPackageLimits.MaxPackFiles} files.");
        }

        long next = 0;
        long? version = null;
        var files = new List<ScanFileEntry>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in index)
        {
            if (await PackEntryAsync(db, scanId, entry, ct) is not { } listed)
            {
                problems.Add($"{entry.Name}: not a file of this scan's manifest.");
                next += entry.Bytes ?? 0;
                continue;
            }

            var (entryVersion, expected) = listed;
            if (version is { } first && first != entryVersion)
            {
                // A begin changed the manifest while the index was read: its entries were checked against two versions.
                throw new ScanUploadException(ScanUploadException.Conflict, "The scan was begun again while the pack arrived; send it again.");
            }

            version = entryVersion;
            if (entry.Offset != next || entry.Bytes != expected.Bytes || entry.Sha256 != expected.Sha256 || !names.Add(entry.Name!)
                || expected.Bytes > ScanPackageLimits.MaxPackedFileBytes)
            {
                problems.Add($"{entry.Name}: not at offset {next}, not the manifest's size or SHA-256, sent twice, or too large for a pack.");
            }

            next += entry.Bytes ?? 0;
            files.Add(expected);
        }

        if (next > ScanPackageLimits.MaxPackBytes || (filesLength is { } sent && sent != next))
        {
            problems.Add($"A pack's files add up to at most {ScanPackageLimits.MaxPackBytes} bytes, and the body ends with the last of them.");
        }

        return problems.Count == 0
            ? (version ?? 0, files)
            : throw new ScanUploadException(ScanUploadException.BadRequest, "The pack's index is not valid.", problems);
    }

    /// <summary>The manifest's entry for a pack entry, or null when the manifest does not list its name.</summary>
    private static async Task<(long Version, ScanFileEntry Entry)?> PackEntryAsync(
        BlocwerkDbContext db, Guid scanId, ScanPackEntry entry, CancellationToken ct)
    {
        try
        {
            return await FileOfAsync(db, scanId, entry.Name ?? string.Empty, ct);
        }
        catch (ScanUploadException ex) when (ex.StatusCode == ScanUploadException.NotFound)
        {
            return null;
        }
    }
}
