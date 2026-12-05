// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// Checks a result zip against its job and unpacks it (<c>docs/scan-processing.md</c>, "The result zip"): every entry a
/// taken name, listed in <c>result.json</c> with its size and hash, nothing listed missing, the limits kept, and the job's
/// ids, model and photos matched (<see cref="ScanResultChecks"/>). Sizes and hashes are checked while the files are
/// written, so a zip that lies about a size stops at it. Throws <see cref="InvalidDataException"/> with the reason and leaves
/// nothing in the folder.
/// </summary>
public static class ScanResultUnpacker
{
    /// <summary>The largest <c>result.json</c> (or bundle copy) read into memory.</summary>
    private const int MaxDocumentBytes = 64 * 1024 * 1024;

    /// <summary>Unix file type bits of a symbolic link in a zip entry's external attributes.</summary>
    private const int LinkType = 0xA000;

    /// <summary>Checks <paramref name="zipPath"/> against <paramref name="job"/> and unpacks it into <paramref name="folder"/> (made new).</summary>
    public static async Task<ScanResultDocument> UnpackAsync(string zipPath, string folder, ScanJobDocument job, CancellationToken ct)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        Directory.CreateDirectory(folder);
        try
        {
            return await UnpackIntoAsync(zipPath, Path.GetFullPath(folder), job, ct);
        }
        catch
        {
            Directory.Delete(folder, recursive: true);
            throw;
        }
    }

    private static async Task<ScanResultDocument> UnpackIntoAsync(string zipPath, string folder, ScanJobDocument job, CancellationToken ct)
    {
        using var zip = Open(zipPath);
        Require(zip.Entries.Count <= ScanResultNames.MaxEntries, $"The result has more than {ScanResultNames.MaxEntries} entries.");
        var resultEntry = zip.GetEntry(ScanResultDocument.FileName) ?? throw new InvalidDataException("The result has no result.json.");
        var result = ScanResultDocument.Parse(Encoding.UTF8.GetString(await ReadSmallAsync(resultEntry, ct)));
        ScanResultChecks.MatchJob(result, job);
        var listed = Listed(result);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName == ScanResultDocument.FileName || (entry.FullName.EndsWith('/') && entry.Length == 0))
            {
                continue;
            }

            var file = Take(entry, listed, seen);
            total += file?.Bytes ?? 0;
            Require(total <= ScanResultNames.MaxUnpackedBytes, "The result is larger than 6 GB unpacked.");
            await TakeEntryAsync(entry, file, folder, job, ct);
        }

        var missing = listed.Keys.Where(n => !seen.Contains(n)).Order(StringComparer.Ordinal).ToList();
        Require(missing.Count == 0, $"result.json lists {string.Join(", ", missing.Take(5))}, which the zip does not have.");
        ScanResultChecks.MatchFolder(folder, job);
        return result;
    }

    /// <summary>The entry's listing (null for an unlisted bundle copy); refuses a name not taken, a link or a duplicate.</summary>
    private static ScanResultFile? Take(ZipArchiveEntry entry, Dictionary<string, ScanResultFile> listed, HashSet<string> seen)
    {
        var name = entry.FullName;
        if (ScanResultNames.Refusal(name) is { } refusal)
        {
            throw new InvalidDataException(refusal);
        }

        Require(((entry.ExternalAttributes >> 16) & 0xF000) != LinkType, $"The entry {name} is a link.");
        Require(seen.Add(name), $"The zip has {name} twice.");
        if (listed.TryGetValue(name, out var file))
        {
            return file;
        }

        Require(ScanResultNames.BundleCopies.Contains(name), $"The entry {name} is not listed in result.json.");
        return null;
    }

    /// <summary>A bundle copy is checked against the job (and its listing, if any); any other file is written and checked.</summary>
    private static async Task TakeEntryAsync(ZipArchiveEntry entry, ScanResultFile? file, string folder, ScanJobDocument job, CancellationToken ct)
    {
        if (ScanResultNames.BundleCopies.Contains(entry.FullName))
        {
            var bytes = await ReadSmallAsync(entry, ct);
            ScanResultChecks.MatchBundleCopy(entry.FullName, bytes, job);
            Require(file is null || (bytes.LongLength == file.Bytes && Sha256(bytes) == file.Sha256), $"{entry.FullName} does not match its size or SHA-256 in result.json.");
            return;
        }

        var target = Path.GetFullPath(Path.Combine(folder, entry.FullName));
        Require(target.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal), $"The entry {entry.FullName} points out of the result.");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await WriteCheckedAsync(entry, target, file!, ct);
    }

    private static async Task WriteCheckedAsync(ZipArchiveEntry entry, string target, ScanResultFile file, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long written = 0;
        await using (var input = entry.Open())
        await using (var output = File.Create(target))
        {
            int read;
            while ((read = await input.ReadAsync(buffer, ct)) > 0)
            {
                written += read;
                Require(written <= file.Bytes, $"{entry.FullName} is larger than result.json says.");
                hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
            }
        }

        Require(written == file.Bytes, $"{entry.FullName} is smaller than result.json says.");
        Require(Convert.ToHexStringLower(hash.GetHashAndReset()) == file.Sha256, $"{entry.FullName} does not match its SHA-256 in result.json.");
    }

    private static Dictionary<string, ScanResultFile> Listed(ScanResultDocument result)
    {
        var listed = new Dictionary<string, ScanResultFile>(StringComparer.Ordinal);
        foreach (var file in result.Files)
        {
            Require(file.Name != ScanResultDocument.FileName, "result.json lists itself.");
            Require(listed.TryAdd(file.Name, file), $"result.json lists {file.Name} twice.");
        }

        return listed;
    }

    private static ZipArchive Open(string zipPath)
    {
        try
        {
            return ZipFile.OpenRead(zipPath);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            throw new InvalidDataException("The result is not a readable zip.", ex);
        }
    }

    private static async Task<byte[]> ReadSmallAsync(ZipArchiveEntry entry, CancellationToken ct)
    {
        Require(entry.Length <= MaxDocumentBytes, $"{entry.FullName} is too large.");
        await using var input = entry.Open();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(chunk, ct)) > 0)
        {
            // Stops at the cap whatever the entry's header claims.
            Require(buffer.Length + read <= MaxDocumentBytes, $"{entry.FullName} is too large.");
            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void Require(bool ok, string reason)
    {
        if (!ok)
        {
            throw new InvalidDataException(reason);
        }
    }
}
