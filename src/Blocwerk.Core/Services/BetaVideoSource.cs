// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>The file of a clip that ffmpeg reads: the stored one, or a temp file written from a legacy clip's bytes.</summary>
/// <param name="Path">Where the file is.</param>
/// <param name="LegacyTemp">The temp file to delete afterwards, if one was written.</param>
internal sealed record BetaVideoSource(string Path, string? LegacyTemp)
{
    /// <summary>Finds the file, or writes it.</summary>
    /// <param name="contexts">For a legacy clip's bytes.</param>
    /// <param name="storage">The clip store.</param>
    /// <param name="videoId">The clip.</param>
    /// <param name="stored">What its row says about the file.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The file.</returns>
    /// <exception cref="InvalidOperationException">There is no file and there are no bytes.</exception>
    public static async Task<BetaVideoSource> ResolveAsync(
        RootDbContextFactory contexts, IBetaVideoStorage storage, Guid videoId, BetaVideoStored stored, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(stored.StoragePath))
        {
            var path = storage.ResolvePhysicalPath(stored.StoragePath);
            if (path is null || !File.Exists(path))
            {
                throw new InvalidOperationException("The stored clip file is missing.");
            }

            return new BetaVideoSource(path, null);
        }

        if (!stored.HasData)
        {
            throw new InvalidOperationException("The clip has neither a stored file nor legacy bytes.");
        }

        await using var db = contexts.CreateUnfilteredDbContext();
        var bytes = await db.BetaVideos.AsNoTracking().Where(v => v.Id == videoId).Select(v => v.Data).FirstOrDefaultAsync(ct);
        if (bytes is not { Length: > 0 })
        {
            throw new InvalidOperationException("The legacy clip bytes could not be read.");
        }

        var extension = System.IO.Path.GetExtension(stored.FileName ?? string.Empty);
        var temp = storage.CreateTempPath(string.IsNullOrEmpty(extension) ? ".bin" : extension);
        await File.WriteAllBytesAsync(temp, bytes, ct);
        return new BetaVideoSource(temp, temp);
    }
}
