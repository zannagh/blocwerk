// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Capture.Retention;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// A scan folder's raw files: the uploaded package (everything outside <c>derived/</c>) and leftover unpacked results.
/// What the server made from the scan stays: <c>derived/</c> (point cloud, job records); panel photos, zoom tiles and
/// meshes are copies in other stores and are not in the folder at all. Also the retention marks, small files in
/// <c>derived/</c>: when the admins were warned, when removing the raw files began, and when it was done.
/// </summary>
public static class ScanRawFiles
{
    private const string Derived = "derived";
    private const string WarnedMark = "retention-warned";
    private const string RemovingMark = "raw-removing";
    private const string RemovedMark = "raw-removed";
    private const string PhotosMark = "photos-removed";

    public static long Size(ScanStorage storage, Guid scanId) =>
        Entries(storage, scanId).Sum(e => Directory.Exists(e) ? RetentionFiles.FolderSize(e) : new FileInfo(e).Length);

    /// <summary>
    /// Marks the raw files as being removed, deletes them, then marks them removed: an interrupted delete keeps the first
    /// mark only, and a later run finishes it. <paramref name="delete"/> removes one entry (tests replace it).
    /// </summary>
    public static void Delete(ScanStorage storage, Guid scanId, DateTimeOffset now, Action<string>? delete = null)
    {
        Write(storage, scanId, RemovingMark, now);
        foreach (var entry in Entries(storage, scanId))
        {
            (delete ?? DeleteEntry)(entry);
        }

        Write(storage, scanId, RemovedMark, now);
    }

    public static void DeleteEntry(string entry)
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

    /// <summary>Deletes one uploaded photo, because the wall photo made of it was removed for good, and remembers its name.</summary>
    public static void DeletePhoto(ScanStorage storage, Guid scanId, string name)
    {
        var path = storage.FilePath(scanId, name);
        if (File.Exists(path))
        {
            // The mark first: the file must not be reported as missing in between.
            File.AppendAllLines(Path.Combine(Directory.CreateDirectory(Path.Combine(storage.Folder(scanId), Derived)).FullName, PhotosMark), [name]);
            File.Delete(path);
        }
    }

    /// <summary>The names of the photos <see cref="DeletePhoto"/> removed.</summary>
    public static IReadOnlySet<string> PhotosRemoved(ScanStorage storage, Guid scanId)
    {
        var path = Path.Combine(storage.Folder(scanId), Derived, PhotosMark);
        return File.Exists(path) ? File.ReadAllLines(path).ToHashSet(StringComparer.Ordinal) : new HashSet<string>();
    }

    /// <summary>When retention finished removing the raw files, or null.</summary>
    public static DateTimeOffset? RemovedAt(ScanStorage storage, Guid scanId) => Read(storage, scanId, RemovedMark);

    /// <summary>When removing began and has not finished, or null.</summary>
    public static DateTimeOffset? RemovingSince(ScanStorage storage, Guid scanId) =>
        RemovedAt(storage, scanId) is null ? Read(storage, scanId, RemovingMark) : null;

    /// <summary>True once removing began: the files can no longer be relied on, whether or not all are gone yet.</summary>
    public static bool IsGone(ScanStorage storage, Guid scanId) =>
        Read(storage, scanId, RemovingMark) is not null || RemovedAt(storage, scanId) is not null;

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
