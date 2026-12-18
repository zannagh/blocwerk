// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// The <c>/a/</c> answers for the public audience. It never gets the stored bytes: a photo is served without its metadata
/// (<see cref="PublicPhotoCleaner"/>) under its own ETag, and refused when it cannot be cleaned. That check comes before
/// everything else, so a GET, a HEAD and a conditional request (the 304) of the same photo are answered or refused alike.
/// </summary>
internal static class PublicAssetResponse
{
    /// <summary>The photo at its stored size, cleaned.</summary>
    public static async Task<IResult> OriginalAsync(HttpContext http, IAssetResolver resolver, ResolvedAsset asset, CancellationToken ct)
    {
        if (await CleanedOriginalAsync(resolver, asset, ct) is not { } cleaned)
        {
            return ImageResponse.NotFound(http);
        }

        if (AssetResponse.Prepare(http, asset, AssetResponse.Etag(asset.Hex + "-public")) is { } early)
        {
            return early;
        }

        return HttpMethods.IsHead(http.Request.Method)
            ? AssetResponse.Head(http, asset.ContentType, cleaned.LongLength)
            : Results.File(cleaned, asset.ContentType);
    }

    /// <summary>A rendition of the photo, cleaned too: an encoder may carry a profile over, and a small source comes back as stored.</summary>
    public static async Task<IResult> VariantAsync(
        HttpContext http,
        IAssetResolver resolver,
        IImageVariantCache variants,
        IDbContextFactory<BlocwerkDbContext> dbContextFactory,
        ResolvedAsset asset,
        int width,
        CancellationToken ct)
    {
        if (await CleanedOriginalAsync(resolver, asset, ct) is not { } original)
        {
            return ImageResponse.NotFound(http);
        }

        if (AssetResponse.Prepare(http, asset, AssetResponse.Etag($"{asset.Hex}-{width}-public")) is { } early)
        {
            return early;
        }

        // The rendition comes from the variant cache (its file, after the first request); its cleaned copy is kept by key.
        var key = await AssetLegacyVariantKeys.ForAsync(dbContextFactory, asset, ct);
        var variant = await variants.GetOrCreateAsync(key, width, () => resolver.LoadAsync(asset, ct), ct, originalVerified: true);
        if (variant is null)
        {
            return ImageResponse.NotFound(http);
        }

        var body = variant.IsOriginal ? original : PublicPhotoCleaner.Clean($"{asset.Hex}-{width}", variant.Bytes);
        var type = variant.IsOriginal ? asset.ContentType : variant.ContentType;
        if (body is null)
        {
            return ImageResponse.NotFound(http);
        }

        return HttpMethods.IsHead(http.Request.Method) ? AssetResponse.Head(http, type, body.LongLength) : Results.File(body, type);
    }

    // The kept cleaned copy first, so the stored photo is not read again; otherwise it is loaded and cleaned once.
    private static async Task<byte[]?> CleanedOriginalAsync(IAssetResolver resolver, ResolvedAsset asset, CancellationToken ct)
    {
        if (PublicPhotoCleaner.Find(asset.Hex) is { } kept)
        {
            return kept;
        }

        return await resolver.LoadAsync(asset, ct) is { } stored ? PublicPhotoCleaner.Clean(asset.Hex, stored) : null;
    }
}
