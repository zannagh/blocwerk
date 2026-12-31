// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Services.HoldProducts;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// Serves a shared hold product's picture. An approved product's picture is catalogue data, not personal, and the boulder
/// pages that show it are reachable by share links, so any caller may fetch it. A waiting or rejected product's picture,
/// and a proposed change's (<c>?proposed=true</c>), reach only the product's creator and app admins; anyone else gets the
/// same 404 as for a product without a picture. A merged product's old id answers with the product it became. The hash is
/// the ETag either way (304s), and every answer is <c>private, no-cache</c>, so a decision is never served from a cache.
/// With <c>?wall=</c> and <c>v=</c> (the picture's hash) it is the picture that wall shows, under the wall's own rights
/// (member, share link's <c>token</c>, tablet, public wall); a hash the wall no longer shows is a 404.
/// </summary>
public static class HoldProductImageEndpoints
{
    /// <summary>The route of a product's picture; the documents name the picture's hash, which a client may append as <c>?v=</c>.</summary>
    public const string Route = "/api/hold-products/{productId:guid}/image";

    public static void MapHoldProductImages(this WebApplication app)
    {
        app.MapMethods(Route, [HttpMethods.Get, HttpMethods.Head], (
                Guid productId, bool? proposed, Guid? wall, string? v, string? token, HttpContext http, IHoldProductService products, IWallHoldProductService walls) =>
            wall is { } wallId
                ? ServeWallAsync(wallId, productId, v ?? string.Empty, token, http, products, walls)
                : ServeAsync(productId, proposed == true, http, products))
            .WithMetadata(new OpenApiAppRouteAttribute())
            .Produces<Stream>(StatusCodes.Status200OK, "application/octet-stream")
            .Produces(StatusCodes.Status404NotFound);
    }

    /// <summary>The route's answer: the picture, a 304, or a 404 for none or one the caller may not see.</summary>
    public static async Task<IResult> ServeAsync(Guid productId, bool proposed, HttpContext http, IHoldProductService products)
    {
        var picture = await products.PictureAsync(productId, proposed);
        return await AnswerAsync(picture, http, products);
    }

    /// <summary>The same for the picture a wall shows of a product.</summary>
    public static async Task<IResult> ServeWallAsync(
        Guid wallId, Guid productId, string sha, string? token, HttpContext http, IHoldProductService products, IWallHoldProductService walls) =>
        await AnswerAsync(await walls.PictureAsync(wallId, productId, sha, token), http, products);

    // Metadata first, bytes second: a browser holding this picture is answered with a 304 off the row alone.
    private static async Task<IResult> AnswerAsync(HoldProductPicture? picture, HttpContext http, IHoldProductService products)
    {
        if (picture is null)
        {
            return Results.NotFound();
        }

        return await ImageResponse.ConditionalAsync(
            http,
            $"\"{ContentHash.ToHex(picture.Sha256)}\"",
            picture.ContentType,
            picture.Length,
            () => products.PictureBytesAsync(picture));
    }
}
