// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// Serves a shared hold product's picture. A product is a catalogue entry, not personal data, and the boulder pages that
/// show it are reachable by share links, so any caller may fetch it (an API key too, for the app). A merged product's
/// old id answers with the picture of the product it became. 404 without a picture.
/// </summary>
public static class HoldProductImageEndpoints
{
    /// <summary>The route of a product's picture; the documents name the picture's hash, which a client may append as <c>?v=</c>.</summary>
    public const string Route = "/api/hold-products/{productId:guid}/image";

    public static void MapHoldProductImages(this WebApplication app)
    {
        app.MapMethods(Route, [HttpMethods.Get, HttpMethods.Head], async (
            Guid productId,
            HttpContext http,
            IDbContextFactory<BlocwerkDbContext> dbContextFactory) =>
        {
            await using var db = await dbContextFactory.CreateDbContextAsync();

            // Metadata first, bytes second: a browser holding this picture is answered with a 304 off this row alone.
            var image = await db.HoldProducts.AsNoTracking()
                .Where(p => p.Id == productId)
                .Select(p => p.MergedIntoId ?? p.Id)
                .Join(db.HoldProducts, id => id, p => p.Id, (_, p) => new { p.Id, Length = p.Image!.Length, p.ImageContentType, p.ImageSha256 })
                .FirstOrDefaultAsync();
            if (image is null || image.ImageSha256 is null || image.Length == 0)
            {
                return Results.NotFound();
            }

            return await ImageResponse.ConditionalAsync(
                http,
                $"\"{ContentHash.ToHex(image.ImageSha256)}\"",
                image.ImageContentType,
                image.Length,
                () => db.HoldProducts.AsNoTracking().Where(p => p.Id == image.Id).Select(p => p.Image).FirstOrDefaultAsync());
        });
    }
}
