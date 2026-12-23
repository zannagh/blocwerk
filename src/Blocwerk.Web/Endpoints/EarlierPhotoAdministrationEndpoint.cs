// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// An earlier photo of any wall, for the administration page that removes one. The wall's own photo addresses answer its
/// members only. The service decides again and logs the look, so no copy is kept: every look asks here.
/// </summary>
public static class EarlierPhotoAdministrationEndpoint
{
    /// <summary>The photo at a width of <see cref="ImageVariants.Widths"/>.</summary>
    public const string Route = "/administration/earlier-photos/{wallId:guid}/{kind}/{id:guid}/{width:int}";

    public static void MapEarlierPhotoAdministration(this WebApplication app) =>
        app.MapGet(Route, HandleAsync).RequireAuthorization(BlocwerkPolicies.AppAdmin).DenyApiKeyPrincipals();

    /// <summary>The photo's address.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="photo">The photo.</param>
    /// <param name="width">One of the widths the server makes.</param>
    /// <returns>The address.</returns>
    public static string Url(Guid wallId, EarlierPhoto photo, int width) =>
        $"/administration/earlier-photos/{wallId}/{photo.Kind}/{photo.Id}/{width}";

    internal static async Task<IResult> HandleAsync(
        Guid wallId,
        EarlierPhotoKind kind,
        Guid id,
        int width,
        HttpContext http,
        [FromServices] IEarlierPhotoAdministration photos,
        [FromServices] IImageVariantCache variants,
        CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        if (!ImageVariants.IsAllowed(width))
        {
            return Results.NotFound();
        }

        try
        {
            if (await photos.PhotoAsync(wallId, kind, id, ct) is not { } photo)
            {
                return Results.NotFound();
            }

            var key = new ImageVariantKey(string.Empty, string.Empty, photo.Sha);
            var variant = await variants.GetOrCreateAsync(key, width, () => Task.FromResult<byte[]?>(photo.Bytes), ct);
            return variant is null ? Results.NotFound() : Results.File(variant.Bytes, variant.IsOriginal ? photo.ContentType : variant.ContentType);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException or ApiKeySessionRestrictedException or UserFacingException)
        {
            return Results.NotFound();
        }
    }
}
