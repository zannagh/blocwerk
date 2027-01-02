// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.HoldScans;

/// <summary>Writes and reads <c>record.json</c>.</summary>
public static class HoldScanRecords
{
    private const int Version = 1;
    private const int MaxLength = 64 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task WriteAsync(IHoldScanStore store, HoldScan scan, CancellationToken ct)
    {
        var record = new HoldScanRecord(
            Version,
            scan.UserId,
            scan.Id,
            scan.Name,
            scan.Way,
            scan.CreatedAt,
            scan.CompletedAt,
            scan.Bytes,
            Hex(scan.Sha256)!,
            Hex(scan.ModelSha256),
            Hex(scan.PreviewSha256));
        using var content = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(record, Json));
        await store.PutAsync(scan.Folder!.Value, HoldScanFile.Record, content, ct);
    }

    /// <summary>The scan's record, or null when there is none that can be read.</summary>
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
            return record is { Version: Version } && IsWhole(record) ? record : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsWhole(HoldScanRecord record) =>
        record.Name is { Length: <= 200 } && record.Way is { Length: <= 32 } && IsHash(record.Sha256)
        && (record.ModelSha256 is null || IsHash(record.ModelSha256))
        && (record.PreviewSha256 is null || IsHash(record.PreviewSha256));

    private static bool IsHash(string? hex) => hex is { Length: 64 } && hex.All(char.IsAsciiHexDigit);

    private static string? Hex(byte[]? hash) => hash is null ? null : Convert.ToHexStringLower(hash);
}
