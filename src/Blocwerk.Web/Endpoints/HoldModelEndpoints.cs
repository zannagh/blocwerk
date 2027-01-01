// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Services.HoldProducts;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// Serves a hold product's 3D shape to whoever may see the wall: a member (cookie or the app's key), a share link's
/// <c>token</c>, the wall tablet, anybody for a public wall. The address names the file's hash (<c>v</c>), which is also
/// the ETag; like the product pictures it is asked again before every reuse.
/// </summary>
public static class HoldModelEndpoints
{
    public const string Route = "/api/v1/walls/{wallId:guid}/hold-products/{productId:guid}/model";

    public const string ContentType = "model/gltf-binary";

    public static void MapHoldModels(this WebApplication app)
    {
        app.MapGet(Route, ServeAsync)

            // Open to all, but marked as decided: only then may the app's key sign a request in here.
            .RequireAuthorization(policy => policy.RequireAssertion(_ => true))
            .DenyApiKeyPrincipalsExceptDevices()
            .WithMetadata(new OpenApiAppRouteAttribute())
            .Produces<Stream>(StatusCodes.Status200OK, ContentType)
            .Produces(StatusCodes.Status404NotFound);
    }

    /// <summary>The route's answer: the file, a 304, or a 404 for none or one the caller may not have.</summary>
    public static async Task<IResult> ServeAsync(
        Guid wallId, Guid productId, string? v, string? token, HttpContext http, IWallHoldProductService walls)
    {
        if (await walls.ModelAsync(wallId, productId, v ?? string.Empty, token) is not { } model)
        {
            return Results.NotFound();
        }

        var etag = $"\"{ContentHash.ToHex(model.Sha256)}\"";
        http.Response.Headers.ETag = etag;
        http.Response.Headers.CacheControl = ImageResponse.MutableCacheControl;
        return ImageResponse.Matches(http.Request, etag)
            ? Results.StatusCode(StatusCodes.Status304NotModified)
            : Results.File(model.Path, ContentType);
    }
}
