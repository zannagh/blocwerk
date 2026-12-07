// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// Scans marked Importing whose result waits for <see cref="ScanResultImportWorker"/>, so the sweep of interrupted imports
/// leaves them alone until the import holds the scan's lock. In process, like those locks: after a restart it is empty,
/// and the sweep marks such a scan failed with its result kept for Retry.
/// </summary>
internal static class ScanImportsWaiting
{
    private static readonly ConcurrentDictionary<Guid, bool> Scans = new();

    public static void Add(Guid scanId) => Scans[scanId] = true;

    public static bool Has(Guid scanId) => Scans.ContainsKey(scanId);

    public static void Remove(Guid scanId) => Scans.TryRemove(scanId, out _);
}
