// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.HoldScans;

/// <summary>Hold scans on disk, under <c>hold-scans/</c> of the wall-image storage root, a folder each.</summary>
public sealed class DiskHoldScanStore(BlocwerkSettings settings) : IHoldScanStore
{
    private readonly string root = Path.GetFullPath(Path.Combine(settings.WallImage.StoragePath, "hold-scans"));

    public HoldScanStoreKind Kind => HoldScanStoreKind.Disk;

    public async Task PutAsync(Guid folder, HoldScanFile file, Stream content, CancellationToken ct)
    {
        var target = PathOf(folder, file);
        var directory = FolderOf(folder);
        Directory.CreateDirectory(directory);

        // Beside the file, so the last step is a rename on one volume and never a half file.
        var temporary = $"{target}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await content.CopyToAsync(stream, ct);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
            if (!Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }
    }

    public Task<Stream?> OpenReadAsync(Guid folder, HoldScanFile file, long offset, CancellationToken ct)
    {
        var path = PathOf(folder, file);
        if (!File.Exists(path))
        {
            return Task.FromResult<Stream?>(null);
        }

        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        stream.Seek(offset, SeekOrigin.Begin);
        return Task.FromResult<Stream?>(stream);
    }

    public Task<long?> SizeAsync(Guid folder, HoldScanFile file, CancellationToken ct)
    {
        var info = new FileInfo(PathOf(folder, file));
        return Task.FromResult<long?>(info.Exists ? info.Length : null);
    }

    public Task DeleteAsync(Guid folder, CancellationToken ct)
    {
        var directory = FolderOf(folder);
        if (Directory.Exists(directory))
        {
            File.Delete(PathOf(folder, HoldScanFile.Record));
            Directory.Delete(directory, recursive: true);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Guid>> ListAsync(CancellationToken ct)
    {
        var folders = new List<Guid>();
        if (Directory.Exists(root))
        {
            foreach (var directory in Directory.EnumerateDirectories(root))
            {
                if (Guid.TryParseExact(Path.GetFileName(directory), "N", out var folder))
                {
                    folders.Add(folder);
                }
            }
        }

        return Task.FromResult<IReadOnlyList<Guid>>(folders);
    }

    private string FolderOf(Guid folder) => Path.Combine(root, folder.ToString("N"));

    private string PathOf(Guid folder, HoldScanFile file) => Path.Combine(FolderOf(folder), HoldScanFileNames.NameOf(file));
}
