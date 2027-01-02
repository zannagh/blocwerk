// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.HoldScans;

/// <summary>Writes and reads <c>record.json</c>.</summary>
public static class HoldScanRecords
{
    private const int Version = 1;
    private const int MaxLength = 64 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The record of a scan whose <paramref name="files"/> were checked from what is stored.</summary>
    public static HoldScanRecord Of(HoldScan scan, IReadOnlyList<HoldScanRecordFile> files) => new(
        Version,
        scan.UserId,
        scan.Id,
        scan.Name,
        scan.Way,
        scan.CreatedAt,
        scan.CompletedAt,
        scan.Bytes,
        files);

    /// <summary>
    /// Writes the record anew where it names another owner than the complete scan's row, as after an account merge.
    /// What it says about the files stays.
    /// </summary>
    public static async Task RepairAsync(IHoldScanStore store, HoldScanFolders folders, HoldScan scan, CancellationToken ct)
    {
        if (scan is { Status: HoldScanStatus.Complete, Folder: { } folder }
            && await ReadAsync(store, folder, ct) is { } record
            && (record.UserId != scan.UserId || record.ScanId != scan.Id))
        {
            await WriteAsync(folders, folder, record with { UserId = scan.UserId, ScanId = scan.Id }, ct);
        }
    }

    /// <summary>Stores the record.</summary>
    /// <returns>False when the folder is no longer the scan's.</returns>
    public static async Task<bool> WriteAsync(HoldScanFolders folders, Guid folder, HoldScanRecord record, CancellationToken ct)
    {
        using var content = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(record, Json));
        return await folders.PutAsync(folder, HoldScanFile.Record, content, ct);
    }

    /// <summary>
    /// The scan's record, or null when there is none that says whose it is. What it says about the files is checked
    /// against them by <see cref="HoldScanVerifier"/>, not here.
    /// </summary>
    public static async Task<HoldScanRecord?> ReadAsync(IHoldScanStore store, Guid folder, CancellationToken ct)
    {
        if (await store.SizeAsync(folder, HoldScanFile.Record, ct) is not (> 0 and <= MaxLength))
        {
            return null;
        }

        await using var content = await store.OpenReadAsync(folder, HoldScanFile.Record, 0, ct);
        if (content is null)
        {
            return null;
        }

        try
        {
            var record = await JsonSerializer.DeserializeAsync<HoldScanRecord>(content, Json, ct);
            return record is { Version: Version, Name.Length: <= 200, Way.Length: <= 32, Files: not null }
                && record.UserId != Guid.Empty && record.ScanId != Guid.Empty
                ? record
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
