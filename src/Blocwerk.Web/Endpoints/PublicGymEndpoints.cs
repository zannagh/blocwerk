// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Access;
using Blocwerk.Core.Public;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// The gyms, one gym with its sections and map, a section's boulders and one boulder, for an app without an account
/// (<see cref="PublicGymReader"/>, the reader of the static pages). Never stored; counted per address as a page load is.
/// Everything a stranger may not see is the same 404, the instance switch off included, and no API key is taken.
/// </summary>
public static class PublicGymEndpoints
{
    /// <summary>The list's route.</summary>
    public const string ListRoute = "/api/gyms/visitor";

    /// <summary>A gym's route.</summary>
    public const string GymRoute = "/api/gyms/{gymId:guid}/visitor";

    /// <summary>A section's route.</summary>
    public const string SectionRoute = "/api/gyms/{gymId:guid}/sections/{sectionId:guid}/visitor";

    /// <summary>A boulder's route.</summary>
    public const string BoulderRoute = "/api/gyms/{gymId:guid}/boulders/{boulderId:guid}/visitor";

    // Nulls are written: every answer always has the same names.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Maps the routes.</summary>
    /// <param name="app">The app.</param>
    /// <param name="publicWalls">The instance switch, read once at start-up.</param>
    public static void MapPublicGyms(this WebApplication app, PublicWallsSwitch publicWalls)
    {
        Map<PublicGymList>(app, publicWalls, ListRoute, ListAsync);
        Map<VisitorGymResponse>(app, publicWalls, GymRoute, GymAsync);
        Map<PublicSection>(app, publicWalls, SectionRoute, SectionAsync);
        Map<PublicGymBoulder>(app, publicWalls, BoulderRoute, BoulderAsync);
    }

    internal static async Task<IResult> ListAsync(HttpContext http, PublicGymReader gyms, CancellationToken ct)
    {
        // Read as the page does: what is no number is the first page, not a refusal without the headers.
        int.TryParse(http.Request.Query["page"], out var page);
        return Answer(await gyms.GymsAsync(page, ct));
    }

    internal static async Task<IResult> GymAsync(Guid gymId, PublicGymReader gyms, CancellationToken ct) =>
        Answer(await gyms.GymAsync(gymId, ct) is { } gym
            ? VisitorGymResponse.Of(gym, gym.Map is null ? [] : await gyms.MapBouldersAsync(gymId, ct))
            : null);

    internal static async Task<IResult> SectionAsync(Guid gymId, Guid sectionId, PublicGymReader gyms, CancellationToken ct) =>
        Answer(await gyms.SectionAsync(gymId, sectionId, ct));

    internal static async Task<IResult> BoulderAsync(Guid gymId, Guid boulderId, PublicGymReader gyms, CancellationToken ct) =>
        Answer(await gyms.BoulderAsync(gymId, boulderId, ct));

    private static IResult Answer<T>(T? body)
        where T : class =>
        body is null ? Results.NotFound() : Results.Json(body, Json);

    private static void Map<TResponse>(WebApplication app, PublicWallsSwitch publicWalls, string route, Delegate handler)
    {
        var mapped = app.MapGet(route, handler)
            .AddEndpointFilter(UnkeyedAndUnstoredAsync)
            .DenyApiKeyPrincipals()
            .WithMetadata(new OpenApiAppRouteAttribute())
            .AddEndpointFilter(PublicVisitEndpoint.CountedAsync)
            .Produces<TResponse>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status429TooManyRequests);
        if (publicWalls.Enabled)
        {
            mapped.RequireAuthorization(BlocwerkPolicies.PublicRead);
        }
        else
        {
            // The policy would answer 401 here; these routes say 404, and the reader reads nothing.
            mapped.RequireAuthorization().AllowAnonymous();
        }
    }

    // A key is not even looked at outside the API prefixes, so it would pass as a stranger: refused by its header.
    private static async ValueTask<object?> UnkeyedAndUnstoredAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        http.Response.Headers.CacheControl = AssetResponse.NoStoreCacheControl;
        return http.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? Results.NotFound()
            : await next(context);
    }
}
