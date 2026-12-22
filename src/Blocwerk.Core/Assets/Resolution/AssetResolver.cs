// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.Manifest;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services.ScanView;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Assets.Resolution;

/// <summary>
/// <see cref="IAssetResolver"/> over the hash columns of PR 2.1. Every lookup is scoped by the wall (geometry through
/// <c>GeometryModel.WallId</c>, videos through their boulder), so a sha of wall A asked for under wall B is a 404 even
/// for a member of both. Rows whose hash is still null are simply not found: their bytes stay on the legacy routes.
/// </summary>
public sealed class AssetResolver(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    IWallImageStorage imageStorage,
    ICaptureFileStore captureFiles,
    FileHashMemo fileHashes,
    VerifiedBlobMemo verifiedBlobs,
    ILogger<AssetResolver> logger,
    IKioskContext? kioskContext = null,
    IKioskKeyValidator? kioskKeys = null,
    PublicOnlyDbContextFactory? publicReads = null) : IAssetResolver
{
    /// <inheritdoc/>
    public async Task<ResolvedAsset?> ResolveAsync(Guid wallId, string sha, string? shareToken, CancellationToken ct)
    {
        var hash = ParseSha(sha);
        if (hash is null)
        {
            return null;
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var access = await AssetAccessGate.DecideAsync(db, wallId, shareToken, currentUserService, kioskContext, kioskKeys, ct, publicReads);
        if (access == AssetAccess.None)
        {
            return null;
        }

        if (access == AssetAccess.Public)
        {
            if (await PublicAssetLookups.FindAsync(publicReads!, wallId, hash, ct) is { } listed)
            {
                return listed with { WallId = wallId, ListedForPublic = true };
            }

            if (!string.IsNullOrEmpty(shareToken) || KioskViewing.IsVisitor(kioskContext))
            {
                return null;
            }

            return await PublicScanFiles.FindAsync(db, publicReads!, captureFiles, wallId, hash, ct);
        }

        var asset = await LookUpAsync(db, wallId, hash, access, ct) is { } found ? found with { WallId = wallId } : null;
        // A visitor's browser keeps no copy past the visit: their assets are never stored, not even in the HTTP cache.
        if (asset is not null && KioskViewing.IsVisitor(kioskContext))
        {
            return asset with { NoStore = true };
        }

        return asset is null || kioskContext is not { IsKiosk: true } || ManifestAudiences.Lists(ManifestAudience.Kiosk, asset.Kind)
            ? asset
            : asset with { NoStore = true };
    }

    /// <inheritdoc/>
    public async Task<byte[]?> LoadAsync(ResolvedAsset asset, CancellationToken ct)
    {
        if (asset.IsStreamed)
        {
            return null;
        }

        if (asset.PhysicalPath is { } path)
        {
            return await ReadFileAsync(asset, path, ct);
        }

        var bytes = await LoadBlobAsync(asset, ct);
        if (bytes is null || verifiedBlobs.Verify(asset, bytes))
        {
            return bytes;
        }

        await MismatchAsync(asset);
        return null;
    }

    // A public asset's bytes are read on the public-only context, like its lookup: nothing on that path lifts a filter.
    private async Task<byte[]?> LoadBlobAsync(ResolvedAsset asset, CancellationToken ct)
    {
        if (asset.ListedForPublic)
        {
            return publicReads is null ? null : await PublicAssetLookups.LoadAsync(publicReads, asset, ct);
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        return await AssetBlobLookups.LoadAsync(db, asset, ct);
    }

    /// <inheritdoc/>
    public async Task<bool> VerifyFileAsync(ResolvedAsset asset, CancellationToken ct)
    {
        if (asset.PhysicalPath is not { } path)
        {
            return false;
        }

        try
        {
            if (await fileHashes.MatchesAsync(path, asset.Sha256, ct))
            {
                return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not hash {Kind} {RowId} at {Path}", asset.Kind, asset.RowId, path);
            return false;
        }

        await MismatchAsync(asset);
        return false;
    }

    /// <summary>
    /// The 32 bytes of a route sha, which must be exactly 64 LOWERCASE hex characters: the form every hashed URL is
    /// built in, and the only one the service worker's route pattern matches, so one asset has one URL.
    /// </summary>
    internal static byte[]? ParseSha(string? sha)
    {
        var hash = ContentHash.FromHex(sha);
        return hash is not null && string.Equals(ContentHash.ToHex(hash), sha, StringComparison.Ordinal) ? hash : null;
    }

    private async Task<ResolvedAsset?> LookUpAsync(BlocwerkDbContext db, Guid wallId, byte[] hash, AssetAccess access, CancellationToken ct)
    {
        // A tablet is no member's own device, whoever is picked on it: it gets the wall's photos as its manifest lists them.
        var member = access == AssetAccess.Member && kioskContext is not { IsKiosk: true };

        // The pages show the active 3D model; files of a replaced or not yet applied one are for members only.
        var everyModel = access == AssetAccess.Member;
        return await AssetBlobLookups.PanelAsync(db, wallId, hash, ct)
            ?? await AssetBlobLookups.WallPhotoAsync(db, wallId, hash, member, ct)
            ?? await AssetBlobLookups.ResetPhotoAsync(db, wallId, hash, ct)
            ?? await AssetFileLookups.GalleryAsync(db, imageStorage, wallId, hash, ct)
            ?? await AssetFileLookups.TextureAsync(db, captureFiles, wallId, hash, everyModel, ct)
            ?? await AssetFileLookups.MaskAsync(db, captureFiles, wallId, hash, everyModel, ct)
            ?? await AssetFileLookups.SplatAsync(db, captureFiles, wallId, hash, everyModel, ct)
            ?? await AssetBlobLookups.VideoThumbnailAsync(db, wallId, hash, access, member, ct)
            ?? (access is AssetAccess.Member or AssetAccess.KioskAnonymous ? await ScanFileAsync(db, wallId, hash, access, ct) : null);
    }

    /// <summary>A file of the scan imagery, which fewer people may see than the wall's other assets (<see cref="ScanViewAccess"/>).</summary>
    private async Task<ResolvedAsset?> ScanFileAsync(BlocwerkDbContext db, Guid wallId, byte[] hash, AssetAccess access, CancellationToken ct)
    {
        // A tablet gets the close-ups its document lists: whole tiles of the photo that is shown.
        var found = kioskContext is { IsKiosk: true }
            ? await PublicScanFiles.ShownAsync(db, captureFiles, wallId, hash, ct)
            : await AssetFileLookups.ScanFileAsync(db, captureFiles, wallId, hash, ct);
        if (found is not { } file)
        {
            return null;
        }

        Guid? userId = access == AssetAccess.Member ? (await currentUserService.GetCurrentUserAsync()).Id : null;
        return await ScanViewAccess.AllowsAsync(db, wallId, userId, kioskContext, kioskKeys, ct) ? file : null;
    }

    /// <summary>
    /// The bytes of a buffered file, checked through <see cref="FileHashMemo"/> (hashed once per file version); null
    /// when the file is gone, unreadable, or no longer hashes to the asset's sha.
    /// </summary>
    private async Task<byte[]?> ReadFileAsync(ResolvedAsset asset, string path, CancellationToken ct)
    {
        try
        {
            var bytes = await fileHashes.ReadVerifiedAsync(path, asset.Sha256, ct);
            if (bytes is null && File.Exists(path))
            {
                await MismatchAsync(asset);
            }

            return bytes;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not read asset file {Path}", path);
            return null;
        }
    }

    /// <summary>
    /// A confirmed mismatch: logged, and the row's hash cleared (<see cref="AssetHashQuarantine"/>) so the row falls back
    /// to its legacy URL and is hashed again, instead of failing closed under a sha it no longer has.
    /// </summary>
    private async Task MismatchAsync(ResolvedAsset asset)
    {
        logger.LogWarning("{Kind} {RowId} no longer hashes to {Sha}; refusing to serve it under that hash", asset.Kind, asset.RowId, asset.Hex);
        try
        {
            await using var db = await dbContextFactory.CreateDbContextAsync(CancellationToken.None);
            await AssetHashQuarantine.ClearAsync(db, asset, logger);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not open a context to clear the hash of {Kind} {RowId}", asset.Kind, asset.RowId);
        }
    }
}
