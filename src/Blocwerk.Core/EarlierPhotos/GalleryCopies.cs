// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>Uploads in a wall's gallery that are the very same file as a removed photo. Other pictures of that day stay.</summary>
public sealed class GalleryCopies(IWallImageStorage storage)
{
    /// <summary>Marks the uploads for deletion with the caller's next save, which also tells every open gallery.</summary>
    /// <param name="db">The caller's context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="shas">The photo's hashes, in hex: the one shown and the one before its crop.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The stored names of their files.</returns>
    internal async Task<List<string>> DropAsync(BlocwerkDbContext db, Guid wallId, IReadOnlySet<string> shas, CancellationToken ct)
    {
        var hashes = shas.Select(s => ContentHash.FromHex(s)!).ToList();
        var images = await db.WallImages.IgnoreQueryFilters()
            .Where(i => i.WallId == wallId && (i.Sha256 == null || hashes.Contains(i.Sha256))).ToListAsync(ct);
        var same = new List<string>();
        foreach (var image in images)
        {
            // An upload from before the hashes has none yet: its file says.
            if (image.Sha256 is null && (await HashAsync(image.StoragePath, ct) is not { } sha || !shas.Contains(sha)))
            {
                continue;
            }

            db.WallImages.Remove(image);
            same.Add(image.StoragePath);
        }

        return same;
    }

    /// <summary>Deletes the files, once their rows are gone for sure.</summary>
    /// <param name="names">What <see cref="DropAsync"/> returned.</param>
    internal void DeleteFiles(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            storage.Delete(name);
        }
    }

    private async Task<string?> HashAsync(string name, CancellationToken ct)
    {
        if (storage.ResolvePhysicalPath(name) is not { } path || !File.Exists(path))
        {
            return null;
        }

        await using var file = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(file, ct));
    }
}
