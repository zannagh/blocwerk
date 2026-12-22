// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Runners;

/// <summary>
/// The file lists of the scans runners are reading, for the scan file routes: parsed from the stored manifest once and kept
/// while the job runs. Apart from the upload's <see cref="ScanFileTables"/> (whose entries a commit forgets), dropped when the
/// job ends, fails or is given back (<see cref="Drop"/>), and bounded: past <see cref="Capacity"/> scans the least recently
/// read goes first.
/// </summary>
internal sealed class ScanJobFileTables
{
    /// <summary>The most scans kept (one scan job runs per runner; a list of 40,000 files is a few MB).</summary>
    public const int Capacity = 4;

    private readonly Lock sync = new();
    private readonly LinkedList<Guid> order = new();
    private readonly Dictionary<Guid, (IReadOnlyDictionary<string, ScanFileEntry> Files, LinkedListNode<Guid> Node)> tables = [];

    /// <summary>Gets how many scans are kept.</summary>
    public int Count
    {
        get
        {
            lock (sync)
            {
                return tables.Count;
            }
        }
    }

    /// <summary>The scan's files by name; empty when it has no stored manifest.</summary>
    /// <param name="scanId">The scan.</param>
    /// <param name="loadManifestJson">Reads the stored manifest, when the list is not kept.</param>
    /// <param name="storedHashes">The SHA-256 of files that are no longer as the manifest lists them, by name; throws when the files must not be sent.</param>
    /// <returns>The files.</returns>
    public async Task<IReadOnlyDictionary<string, ScanFileEntry>> GetAsync(
        Guid scanId,
        Func<Task<string?>> loadManifestJson,
        Func<IReadOnlyCollection<ScanFileEntry>, Task<IReadOnlyDictionary<string, string>>>? storedHashes = null)
    {
        lock (sync)
        {
            if (tables.TryGetValue(scanId, out var kept))
            {
                order.Remove(kept.Node);
                order.AddFirst(kept.Node);
                return kept.Files;
            }
        }

        if (await loadManifestJson() is not { } json)
        {
            return new Dictionary<string, ScanFileEntry>();
        }

        var lists = JsonSerializer.Deserialize<ScanManifestFiles>(json, CapturePackageFiles.Json);
        var files = (lists?.Files ?? []).Concat(lists?.RawFiles ?? []).ToDictionary(f => f.Name!, StringComparer.Ordinal);
        if (storedHashes is not null)
        {
            foreach (var (name, sha) in await storedHashes(files.Values))
            {
                files[name] = files[name] with { Sha256 = sha };
            }
        }

        lock (sync)
        {
            if (!tables.ContainsKey(scanId))
            {
                tables[scanId] = (files, order.AddFirst(scanId));
                while (tables.Count > Capacity && order.Last is { } oldest)
                {
                    tables.Remove(oldest.Value);
                    order.RemoveLast();
                }
            }
        }

        return files;
    }

    /// <summary>The scan's job ended, failed or went back to the queue: its list goes (it is read again when needed).</summary>
    /// <param name="scanId">The scan.</param>
    public void Drop(Guid scanId)
    {
        lock (sync)
        {
            if (tables.Remove(scanId, out var kept))
            {
                order.Remove(kept.Node);
            }
        }
    }
}
