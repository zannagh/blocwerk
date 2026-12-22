// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// EXPERIMENTAL. The web mesh (glTF and its texture) of a geometry version imported from the scan pipeline
/// (<see cref="ScanMeshFiles"/>), for the 3D view. Same posture as <see cref="WallGeometrySplatEndpoints"/>.
/// </summary>
public static class WallGeometryMeshEndpoints
{
    public const string Route = "/api/walls/{wallId:guid}/geometry/{modelId:guid}/mesh";

    public static void MapWallGeometryMeshes(this WebApplication app)
    {
        app.MapMethods(Route, [HttpMethods.Get, HttpMethods.Head], GltfAsync)
            .RequireAuthorization(BlocwerkPolicies.WallGalleryImage)
            .DenyApiKeyPrincipals();
        app.MapMethods(Route + "/texture", [HttpMethods.Get, HttpMethods.Head], TextureAsync)
            .RequireAuthorization(BlocwerkPolicies.WallGalleryImage)
            .DenyApiKeyPrincipals();
        app.MapMethods(Route + "/buffer", [HttpMethods.Get, HttpMethods.Head], BufferAsync)
            .RequireAuthorization(BlocwerkPolicies.WallGalleryImage)
            .DenyApiKeyPrincipals();
    }

    internal static Task<IResult> GltfAsync(
        Guid wallId, Guid modelId, [FromQuery] string? token, ClaimsPrincipal user, HttpContext http, CancellationToken ct) =>
        ServeAsync(wallId, modelId, token, user, http.RequestServices, ScanMeshFiles.GltfName, "model/gltf+json", ct);

    private static Task<IResult> TextureAsync(
        Guid wallId, Guid modelId, [FromQuery] string? token, ClaimsPrincipal user, HttpContext http, CancellationToken ct) =>
        ServeAsync(wallId, modelId, token, user, http.RequestServices, ScanMeshFiles.TextureName, "image/jpeg", ct);

    private static Task<IResult> BufferAsync(
        Guid wallId, Guid modelId, [FromQuery] string? token, ClaimsPrincipal user, HttpContext http, CancellationToken ct) =>
        ServeAsync(wallId, modelId, token, user, http.RequestServices, ScanMeshFiles.BufferName, "application/octet-stream", ct);

    private static async Task<IResult> ServeAsync(
        Guid wallId, Guid modelId, string? token, ClaimsPrincipal user, IServiceProvider services, Func<Guid, string> name, string contentType, CancellationToken ct)
    {
        var factory = services.GetRequiredService<IDbContextFactory<BlocwerkDbContext>>();
        if (user.IsApiKeyPrincipal()
            || !await WallGalleryImageEndpoint.HasWallAccessAsync(
                wallId,
                token,
                services.GetRequiredService<IWallService>(),
                services.GetRequiredService<ICurrentUserService>(),
                factory,
                services.GetRequiredService<IKioskContext>(),
                ct))
        {
            return Results.NotFound();
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        if (await ScanMeshModels.StoredIdAsync(db, wallId, modelId, ct) is not { } id
            || !await GeometryModelAccess.AllowsAsync(db, wallId, modelId, token, services.GetRequiredService<ICurrentUserService>(), ct))
        {
            return Results.NotFound();
        }

        var path = services.GetRequiredService<ICaptureFileStore>().ResolvePhysicalPath(name(id));
        return path is not null && File.Exists(path) ? Results.File(path, contentType) : Results.NotFound();
    }
}
