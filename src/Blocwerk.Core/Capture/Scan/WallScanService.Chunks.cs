// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// Chunked upload of a large file: each chunk goes into the file's <c>.part</c> where the server's bytes end, so a broken
/// upload goes on from what arrived instead of from the start. A chunk that fails part way is cut off again; after a crash
/// the <c>.part</c> may end anywhere, so a client goes on from the byte count it is told, not from a chunk boundary. The
/// last chunk checks the whole file's SHA-256, as a one-request upload does. Reading the progress never changes a file.
/// </summary>
public sealed partial class WallScanService
{
    public async Task<ScanFileProgress> PutChunkAsync(
        Guid wallId, Guid scanId, string name, ScanChunk chunk, string? chunkSha256, long? length, Stream body, CancellationToken ct)
    {
        var db = await OpenForUploaderAsync(wallId, ct);
        await using (db)
        {
            return await FileLocks.RunAsync(
                (scanId, name), () => PutChunkLockedAsync(db, wallId, scanId, name, chunk, chunkSha256, length, body, ct), ct);
        }
    }

    public async Task<ScanFileProgress> GetFileAsync(Guid wallId, Guid scanId, string name, CancellationToken ct)
    {
        var db = await OpenForUploaderAsync(wallId, ct);
        await using (db)
        {
            var (capture, _, _) = await LoadAsync(db, wallId, scanId, ct);
            await EnsureCreatorAsync(db, capture, ct);
            if (capture.Status != WallCaptureStatus.Draft)
            {
                var done = Committed(scanId, name);
                return ScanFileProgress.Of(scanId, name, done.Bytes, done.Bytes);
            }

            var (_, expected) = await FileOfAsync(db, scanId, name, ct);
            return Progress(scanId, expected);
        }
    }

    private async Task<ScanFileProgress> PutChunkLockedAsync(
        BlocwerkDbContext db, Guid wallId, Guid scanId, string name, ScanChunk chunk, string? chunkSha256, long? length, Stream body,
        CancellationToken ct)
    {
        var capture = await db.WallCaptures.AsNoTracking()
                          .FirstOrDefaultAsync(c => c.Id == scanId && c.WallId == wallId && c.GeometryMode == WallCaptureGeometryMode.Device, ct)
                      ?? throw new ScanUploadException(ScanUploadException.NotFound, "There is no scan with this id on this wall.");
        await EnsureCreatorAsync(db, capture, ct);
        if (capture.Status != WallCaptureStatus.Draft)
        {
            var done = Committed(scanId, name);
            return ScanFileProgress.Of(scanId, name, done.Bytes, done.Bytes);
        }

        // No wall query: the capture row found on this wall already proves it (one query less per file).
        var (version, expected) = await FileOfAsync(db, scanId, name, ct);
        var held = Progress(scanId, expected);
        if (held.Status == ScanFileProgress.Partial && held.ReceivedBytes == expected.Bytes)
        {
            // Every byte is here, but the file was not checked and placed (the request ended first): do it now.
            return await FinishAsync(db, scanId, version, expected, ct);
        }

        CheckChunk(expected, chunk, held.ReceivedBytes, length, chunkSha256);
        if (held.Status == ScanFileProgress.Received || chunk.End < held.ReceivedBytes)
        {
            // Already here (a retry of a chunk whose answer was lost): nothing is read.
            return held;
        }

        var reserved = Interlocked.Add(ref bytesInFlight, chunk.Length);
        try
        {
            EnsureSpace(reserved);
            await AppendAsync(scanId, expected, chunk, chunkSha256, body, ct);
        }
        finally
        {
            Interlocked.Add(ref bytesInFlight, -chunk.Length);
        }

        return chunk.End + 1 == expected.Bytes
            ? await FinishAsync(db, scanId, version, expected, ct)
            : ScanFileProgress.Of(scanId, name, expected.Bytes!.Value, chunk.End + 1);
    }

    /// <summary>
    /// The bytes held: all of a placed file, else the length of its <c>.part</c>. Read only (it may run beside the file's
    /// own request). A <c>.part</c> with every byte that is not placed yet is <see cref="ScanFileProgress.Partial"/> with
    /// <c>receivedBytes</c> equal to the size: the next chunk request checks and places it.
    /// </summary>
    private ScanFileProgress Progress(Guid scanId, ScanFileEntry expected)
    {
        var bytes = expected.Bytes!.Value;
        if (storage.Has(scanId, expected.Name!, bytes))
        {
            return ScanFileProgress.Of(scanId, expected.Name!, bytes, bytes);
        }

        var held = ChunkBytes(scanId, expected);
        return new ScanFileProgress(
            scanId, expected.Name!, bytes, held, held > 0 ? ScanFileProgress.Partial : ScanFileProgress.Missing);
    }

    /// <summary>The bytes of the file's <c>.part</c>, when it was started for this very file (its hash beside it).</summary>
    private long ChunkBytes(Guid scanId, ScanFileEntry expected)
    {
        var part = new FileInfo(storage.PartPath(scanId, expected.Name!));
        var sha = storage.PartShaPath(scanId, expected.Name!);
        if (!part.Exists || !File.Exists(sha) || File.ReadAllText(sha) != expected.Sha256)
        {
            return 0;
        }

        return Math.Min(part.Length, expected.Bytes!.Value);
    }

    /// <summary>The chunk bytes held for files of <paramref name="manifest"/> not placed yet; they need no more space.</summary>
    private long HeldChunkBytes(Guid scanId, ScanManifest manifest) =>
        manifest.AllFiles().Where(f => !storage.Has(scanId, f.Name!, f.Bytes!.Value)).Sum(f => ChunkBytes(scanId, f));

    private static void CheckChunk(ScanFileEntry expected, ScanChunk chunk, long held, long? length, string? chunkSha256)
    {
        if (chunkSha256 is null)
        {
            throw new ScanUploadException(
                ScanUploadException.BadRequest, "Send each chunk with X-Chunk-SHA256, its own SHA-256, so a broken chunk is found at once.");
        }

        if (chunk.Total != expected.Bytes)
        {
            throw new ScanUploadException(
                ScanUploadException.Unprocessable, $"{expected.Name} is {expected.Bytes} bytes; the range says {chunk.Total}.");
        }

        if (chunk.Length > ScanPackageLimits.MaxChunkBytes || length > chunk.Length)
        {
            throw new ScanUploadException(
                ScanUploadException.TooLarge, $"A chunk may carry at most {ScanPackageLimits.MaxChunkBytes} bytes, as its range says.");
        }

        if (chunk.End >= held && chunk.Start != held)
        {
            throw new ScanUploadException(
                ScanUploadException.Conflict, $"{expected.Name}: the server holds {held} bytes; send the chunk that starts there.");
        }
    }

    /// <summary>Writes the chunk at its start; a chunk that fails, or is short, or has the wrong hash, is cut off again.</summary>
    private async Task AppendAsync(Guid scanId, ScanFileEntry expected, ScanChunk chunk, string? chunkSha256, Stream body, CancellationToken ct)
    {
        var part = storage.PartPath(scanId, expected.Name!);
        Directory.CreateDirectory(Path.GetDirectoryName(part)!);
        if (chunk.Start == 0)
        {
            // A new start: the .part is written for this very file from here on (an older one of a changed file goes).
            await File.WriteAllTextAsync(storage.PartShaPath(scanId, expected.Name!), expected.Sha256, ct);
        }

        await using var file = new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        if (chunk.Start > 0 && file.Length != chunk.Start)
        {
            // The .part changed since it was measured (a begin dropped it): never fill a gap.
            throw new ScanUploadException(
                ScanUploadException.Conflict, $"{expected.Name}: the server holds {file.Length} bytes; send the chunk that starts there.");
        }

        file.SetLength(chunk.Start);
        file.Seek(chunk.Start, SeekOrigin.Begin);
        var kept = false;
        try
        {
            var received = await CapturePackageFiles.CopyHashedAsync(body, file, chunk.Length, ct);
            if (received.Bytes != chunk.Length)
            {
                throw new ScanUploadException(
                    ScanUploadException.Unprocessable, $"{expected.Name}: the chunk arrived with {received.Bytes} of {chunk.Length} bytes.");
            }

            if (!string.Equals(chunkSha256, received.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new ScanUploadException(ScanUploadException.Unprocessable, $"{expected.Name}: the chunk's SHA-256 is not the one sent.");
            }

            kept = true;
        }
        catch (CaptureFileTooLargeException)
        {
            throw new ScanUploadException(ScanUploadException.TooLarge, $"{expected.Name}: the chunk is longer than its range.");
        }
        finally
        {
            if (!kept)
            {
                file.SetLength(chunk.Start);
            }
        }
    }

    /// <summary>The whole file arrived: its SHA-256 decides; a wrong one starts the file again from its first byte.</summary>
    private async Task<ScanFileProgress> FinishAsync(BlocwerkDbContext db, Guid scanId, long version, ScanFileEntry expected, CancellationToken ct)
    {
        var part = storage.PartPath(scanId, expected.Name!);
        string sha;
        try
        {
            await using var file = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            sha = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, ct));
        }
        catch (FileNotFoundException)
        {
            throw new ScanUploadException(ScanUploadException.Conflict, $"{expected.Name}: its chunks are gone; ask how many bytes the server holds.");
        }

        if (sha != expected.Sha256)
        {
            File.Delete(part);
            throw new ScanUploadException(
                ScanUploadException.Unprocessable,
                $"{expected.Name} arrived whole with SHA-256 {sha}, not {expected.Sha256}; send it again from its start.");
        }

        await CaptureImportLocks.RunAsync(scanId, () => PlaceAsync(db, scanId, version, expected, part, ct), ct);
        return ScanFileProgress.Of(scanId, expected.Name!, expected.Bytes!.Value, expected.Bytes.Value);
    }
}
