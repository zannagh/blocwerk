// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.AppApi;

/// <summary>The server's side of the app API contract: the gate and the route that names the served versions.</summary>
public static class AppApiEndpoints
{
    /// <summary>The route of the served versions, for anyone and never refused.</summary>
    public const string InfoRoute = "/api/v1/info";

    public static IApplicationBuilder UseAppApiContract(this IApplicationBuilder app) => app.UseMiddleware<ClientContractGate>();

    public static IEndpointRouteBuilder MapAppApiInfo(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(InfoRoute, (HttpContext http) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return TypedResults.Ok(new ServerInfoResponse(AppApiContract.Version, AppApiContract.OldestServed));
            })
            .RequireAuthorization()
            .AllowAnonymous();
        return endpoints;
    }
}
