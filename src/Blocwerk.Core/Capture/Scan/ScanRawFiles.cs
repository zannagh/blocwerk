// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Capture.Retention;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// A scan folder's raw files: the uploaded package (everything outside <c>derived/</c>) and leftover unpacked results.
/// What the server made from the scan stays: <c>derived/</c> (point cloud, job records); panel photos, zoom tiles and
/// meshes are copies in other stores and are not in the folder at all. Also the two retention marks, small files in
/// <c>derived/</c>: when the admins were warned and when the raw files went.
/// </summary>
public static class ScanRawFiles
{
    private const string Derived = "derived";
    private const string WarnedMark = "retention-warned";
    private const string RemovedMark = "raw-removed";

    public static long Size(ScanStorage storage, Guid scanId) =>
        Entries(storage, scanId).Sum(e => Directory.Exists(e) ? RetentionFiles.FolderSize(e) : new FileInfo(e).Length);

    /// <summary>Marks the raw files as gone, then deletes them: a delete that fails half way is retried by a later run.</summary>
    public static void Delete(ScanStorage storage, Guid scanId, DateTimeOffset now)
    {
        Write(storage, scanId, RemovedMark, now);
        foreach (var entry in Entries(storage, scanId))
        {
            if (Directory.Exists(entry))
            {
                Directory.Delete(entry, recursive: true);
            }
            else
            {
                File.Delete(entry);
            }
        }
    }

    /// <summary>When retention removed the raw files, or null while they are there.</summary>
    public static DateTimeOffset? RemovedAt(ScanStorage storage, Guid scanId) => Read(storage, scanId, RemovedMark);

    public static DateTimeOffset? WarnedAt(ScanStorage storage, Guid scanId) => Read(storage, scanId, WarnedMark);

    public static void MarkWarned(ScanStorage storage, Guid scanId, DateTimeOffset now) => Write(storage, scanId, WarnedMark, now);

    private static List<string> Entries(ScanStorage storage, Guid scanId)
    {
        var folder = storage.Folder(scanId);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var results = Path.Combine(folder, Derived, "results");
        return Directory.EnumerateFileSystemEntries(folder)
            .Where(e => Path.GetFileName(e) != Derived)
            .Concat(Directory.Exists(results) ? [results] : [])
            .ToList();
    }

    private static DateTimeOffset? Read(ScanStorage storage, Guid scanId, string mark)
    {
        var path = Path.Combine(storage.Folder(scanId), Derived, mark);
        return File.Exists(path)
               && DateTimeOffset.TryParse(File.ReadAllText(path), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
            ? at
            : null;
    }

    private static void Write(ScanStorage storage, Guid scanId, string mark, DateTimeOffset at)
    {
        var folder = Path.Combine(storage.Folder(scanId), Derived);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, mark), at.ToString("O", CultureInfo.InvariantCulture));
    }
}
