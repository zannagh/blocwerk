// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>The file steps of keeping a scan's point cloud: checks, a capped copy, keeping the earlier cloud, leftovers.</summary>
public static class ScanPointCloudFiles
{
    /// <summary>Room left free on the disk beside the cloud.</summary>
    public const long FreeMargin = 512L * 1024 * 1024;

    /// <summary>The name an earlier cloud is kept under when a later one takes its place, e.g. <c>point-cloud-20261205T013000Z.ply</c>.</summary>
    /// <param name="folder">The scan's <c>derived</c> folder.</param>
    /// <param name="at">When it was replaced (UTC).</param>
    /// <returns>A path not yet taken.</returns>
    public static string Archived(string folder, DateTimeOffset at)
    {
        var stamp = at.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var path = Path.Combine(folder, $"point-cloud-{stamp}.ply");
        for (var n = 2; File.Exists(path); n++)
        {
            path = Path.Combine(folder, $"point-cloud-{stamp}-{n.ToString(CultureInfo.InvariantCulture)}.ply");
        }

        return path;
    }

    /// <summary>Whether the file, or a folder between it and <paramref name="root"/>, is a symbolic link.</summary>
    public static bool IsLinked(string full, string root)
    {
        for (FileSystemInfo? at = new FileInfo(full); at is not null && at.FullName.TrimEnd(Path.DirectorySeparatorChar) != root.TrimEnd(Path.DirectorySeparatorChar);
             at = at is FileInfo file ? file.Directory : ((DirectoryInfo)at).Parent)
        {
            if (at.LinkTarget is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Copies <paramref name="source"/> to <paramref name="part"/> from one opened handle: its length checked on the
    /// handle and against the free space, the copy stopped past <paramref name="maxBytes"/>, the copy's header checked.
    /// </summary>
    /// <returns>The bytes copied.</returns>
    public static async Task<long> CopyAsync(string source, string part, long maxBytes, CancellationToken ct)
    {
        await using var from = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, useAsync: true);
        Require(from.Length <= maxBytes, "it is larger than 4 GB");
        var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(part))!).AvailableFreeSpace;
        Require(free - from.Length >= FreeMargin, "there is not enough free space to keep it");
        long copied = 0;
        await using (var to = new FileStream(part, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 20, useAsync: true))
        {
            var buffer = new byte[1 << 20];
            int read;
            while ((read = await from.ReadAsync(buffer, ct)) > 0)
            {
                copied += read;
                Require(copied <= maxBytes, "it is larger than 4 GB");
                await to.WriteAsync(buffer.AsMemory(0, read), ct);
            }

            to.Position = 0;
            ScanPlyHeader.Check(to);
        }

        return copied;
    }

    /// <summary>Moves <paramref name="part"/> to <paramref name="target"/>, keeping an earlier cloud there under a dated name.</summary>
    public static void Replace(string part, string target)
    {
        if (File.Exists(target))
        {
            File.Move(target, Archived(Path.GetDirectoryName(target)!, DateTimeOffset.UtcNow));
        }

        File.Move(part, target);
    }

    /// <summary>Deletes <c>.part</c> files in <paramref name="folder"/> last written before <paramref name="before"/>; returns how many.</summary>
    public static int RemoveParts(string folder, DateTimeOffset before)
    {
        if (!Directory.Exists(folder))
        {
            return 0;
        }

        var stale = new DirectoryInfo(folder).EnumerateFiles("*.part").Where(f => f.LastWriteTimeUtc < before.UtcDateTime).ToList();
        foreach (var file in stale)
        {
            file.Delete();
        }

        return stale.Count;
    }

    /// <summary>Throws the cloud's refusal unless <paramref name="ok"/>.</summary>
    public static void Require(bool ok, string problem)
    {
        if (!ok)
        {
            throw new UserFacingException($"The scan's point cloud cannot be used: {problem}.");
        }
    }
}
