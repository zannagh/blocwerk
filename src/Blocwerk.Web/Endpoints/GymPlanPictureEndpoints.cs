// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Endpoints;

/// <summary>The picture a floor of a gym's map is traced from, for the signed-in people who run the gym. No API key reaches it.</summary>
public static class GymPlanPictureEndpoints
{
    public const string Route = "/api/gyms/{gymId:guid}/map/pictures/{floorId:guid}";

    public static void MapGymPlanPictures(this IEndpointRouteBuilder app) =>
        app.MapGet(Route, GetAsync).RequireAuthorization().DenyApiKeyPrincipals();

    /// <summary>The picture; 404 alike where there is none and for whoever may not see it.</summary>
    public static async Task<IResult> GetAsync(
        Guid gymId, Guid floorId, HttpContext http, IGymPlanPictureService pictures, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        try
        {
            return await pictures.GetAsync(gymId, floorId, ct) is { } picture ? Results.Bytes(picture, "image/jpeg") : Results.NotFound();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException or ApiKeySessionRestrictedException or UserFacingException or TermsNotAcceptedException)
        {
            return Results.NotFound();
        }
    }
}
