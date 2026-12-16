// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Demo;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// The app admin's demo routes, behind the demo card on the wall page: make a demo from a wall, refresh it in place, and
/// read or save its look-over list with its photos. Signed-in app admins only (<see cref="BlocwerkPolicies.AppAdmin"/>), never an API key:
/// the routes sit outside the API-key prefixes and refuse a key principal anyway, and the service checks the admin again.
/// </summary>
/// <remarks>
/// A JSON body, so no form antiforgery; the auth cookie is SameSite=Lax, so another site cannot post with it. A refusal
/// of the service (a wall that is no demo, a look-over that changed meanwhile) is a 400 with its words.
/// </remarks>
public static class DemoAdminEndpoints
{
    /// <summary>Makes a demo of the wall.</summary>
    public const string CreateRoute = "/api/admin/demo/from/{sourceWallId:guid}";

    /// <summary>Refreshes the demo in place.</summary>
    public const string RefreshRoute = "/api/admin/demo/{demoWallId:guid}/refresh";

    /// <summary>The demo's look-over list (GET) and the admin's decisions on it (PUT).</summary>
    public const string LookOverRoute = "/api/admin/demo/{demoWallId:guid}/look-over";

    /// <summary>A photo on the look-over list, by its hash, as the demo would show it.</summary>
    public const string PhotoRoute = "/api/admin/demo/{demoWallId:guid}/photo/{sha}";

    public static void MapDemoAdmin(this WebApplication app)
    {
        app.MapPost(CreateRoute, (Guid sourceWallId, [FromServices] IDemoAdminService demos, CancellationToken ct) =>
                RunAsync(() => demos.CreateAsync(sourceWallId, ct)))
            .RequireAuthorization(BlocwerkPolicies.AppAdmin)
            .DenyApiKeyPrincipals();
        app.MapPost(RefreshRoute, (Guid demoWallId, [FromServices] IDemoAdminService demos, CancellationToken ct) =>
                RunAsync(() => demos.RefreshAsync(demoWallId, ct)))
            .RequireAuthorization(BlocwerkPolicies.AppAdmin)
            .DenyApiKeyPrincipals();
        app.MapGet(LookOverRoute, (Guid demoWallId, [FromServices] IDemoAdminService demos, CancellationToken ct) =>
                RunAsync(() => demos.LookOverAsync(demoWallId, ct)))
            .RequireAuthorization(BlocwerkPolicies.AppAdmin)
            .DenyApiKeyPrincipals();
        app.MapPut(LookOverRoute, (Guid demoWallId, [FromBody] List<DemoLookOverEdit> edits, [FromServices] IDemoAdminService demos, CancellationToken ct) =>
                RunAsync(() => demos.SaveLookOverAsync(demoWallId, edits, ct)))
            .RequireAuthorization(BlocwerkPolicies.AppAdmin)
            .DenyApiKeyPrincipals();
        app.MapGet(PhotoRoute, (Guid demoWallId, string sha, [FromServices] IDemoAdminService demos, CancellationToken ct) =>
                PhotoAsync(() => demos.PhotoAsync(demoWallId, sha, ct)))
            .RequireAuthorization(BlocwerkPolicies.AppAdmin)
            .DenyApiKeyPrincipals();
    }

    internal static async Task<IResult> PhotoAsync(Func<Task<(byte[] Bytes, string ContentType)?>> action)
    {
        try
        {
            return await action() is { } photo ? Results.File(photo.Bytes, photo.ContentType) : Results.NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Results.Forbid();
        }
        catch (InvalidOperationException)
        {
            return Results.NotFound();
        }
    }

    internal static async Task<IResult> RunAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return Results.Ok(await action());
        }
        catch (UnauthorizedAccessException)
        {
            return Results.Forbid();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            return Results.BadRequest(new ApiErrorResponse(ex.Message));
        }
    }
}
