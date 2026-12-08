// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>A pack's files: each streamed to a file of its own and checked, then all placed under one scan lock.</summary>
public sealed partial class WallScanService
{
    /// <summary>
    /// Reads the files' bytes in order. A file held already is read past; the others go to their own file and are kept
    /// in <paramref name="taken"/> when they match. Answers the held ones and a sentence for each that did not match.
    /// </summary>
    private async Task<(List<string> Held, List<string> Problems)> ReceivePackAsync(
        Guid scanId, Guid packId, List<ScanFileEntry> files, Stream body, List<ScanFileEntry> taken, CancellationToken ct)
    {
        var held = new List<string>();
        var problems = new List<string>();
        var buffer = new byte[81920];
        foreach (var file in files)
        {
            var bytes = file.Bytes!.Value;
            if (storage.Has(scanId, file.Name!, bytes))
            {
                await CopyAsync(body, null, bytes, buffer, ct);
                held.Add(file.Name!);
                continue;
            }

            var path = storage.FilePath(scanId, file.Name!) + PackSuffix(packId);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string sha;
            await using (var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                sha = await CopyAsync(body, target, bytes, buffer, ct);
            }

            if (sha == file.Sha256)
            {
                taken.Add(file);
            }
            else
            {
                problems.Add($"{file.Name} arrived with SHA-256 {sha}, not {file.Sha256}.");
            }
        }

        return (held, problems);
    }

    /// <summary>Copies exactly <paramref name="bytes"/> of the body (to nowhere when <paramref name="target"/> is null); answers their SHA-256.</summary>
    private static async Task<string> CopyAsync(Stream body, Stream? target, long bytes, byte[] buffer, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var left = bytes;
        while (left > 0)
        {
            var read = await body.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), ct);
            if (read == 0)
            {
                throw new ScanUploadException(ScanUploadException.Unprocessable, "The pack ended before its last file.");
            }

            hash.AppendData(buffer, 0, read);
            if (target is not null)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), ct);
            }

            left -= read;
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>Places one packed file; a chunked upload of it that was given up (its <c>.part</c>) is no longer needed.</summary>
    private Task PlacePackedFile(Guid scanId, Guid packId, string name)
    {
        File.Move(storage.FilePath(scanId, name) + PackSuffix(packId), storage.FilePath(scanId, name), overwrite: true);
        DeleteIfThere(storage.PartPath(scanId, name));
        DeleteIfThere(storage.PartShaPath(scanId, name));
        return Task.CompletedTask;
    }

    /// <summary>Whether a begin that changed the manifest still lists the file as it was checked (a dropped file is not).</summary>
    private static async Task<bool> StillListedAsync(BlocwerkDbContext db, Guid scanId, ScanFileEntry file, CancellationToken ct)
    {
        try
        {
            return (await FileOfAsync(db, scanId, file.Name!, ct)).Entry == file;
        }
        catch (ScanUploadException ex) when (ex.StatusCode == ScanUploadException.NotFound)
        {
            return false;
        }
    }

    /// <summary>
    /// Moves the pack's checked files into place, under the scan's lock, after one look that the scan still takes files.
    /// A file whose entry a begin changed while the pack streamed is left out (it shows as missing again), and so is one
    /// that another request of the same file holds right now (a chunked or one-request upload): that one places it, so a
    /// pack never touches a <c>.part</c> a chunk is writing. Its lock is only tried, never waited for: a chunk takes its
    /// file's lock before the scan's, which this holds.
    /// </summary>
    private async Task<bool> PlacePackAsync(
        BlocwerkDbContext db, Guid scanId, Guid packId, long version, List<ScanFileEntry> taken, CancellationToken ct)
    {
        var status = await db.WallCaptures.Where(c => c.Id == scanId).Select(c => (WallCaptureStatus?)c.Status).FirstOrDefaultAsync(ct);
        if (status != WallCaptureStatus.Draft)
        {
            throw new ScanUploadException(ScanUploadException.Conflict, "This scan is no longer taking files.");
        }

        var changed = ScanFileTables.Version(scanId) != version;
        foreach (var file in taken.ToList())
        {
            if (changed && !await StillListedAsync(db, scanId, file, ct))
            {
                taken.Remove(file);
                continue;
            }

            if (!await FileLocks.TryRunAsync((scanId, file.Name!), () => PlacePackedFile(scanId, packId, file.Name!)))
            {
                taken.Remove(file);
            }
        }

        return true;
    }
}
