// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Services.ScanView;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// A wall's scan imagery for the photo viewer: which tiles lie over which panel photo, the photos' cameras and the mesh
/// pieces (<see cref="ScanViewDocument"/>). Members and their device keys (<see cref="ScanViewAccess"/>); everyone else,
/// and a wall without scan imagery, is the same 404. The files are read through <see cref="AssetEndpoints"/>.
/// </summary>
public static class ScanViewEndpoint
{
    public const string Route = "/api/walls/{wallId:guid}/scan-view";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void MapScanView(this WebApplication app)
    {
        app.MapMethods(Route, [HttpMethods.Get, HttpMethods.Head], HandleAsync)
            .RequireAuthorization(BlocwerkPolicies.WallSync)
            .DenyApiKeyPrincipalsExceptDevices()
            .RequireDeviceKeySyncRateLimit();
    }

    internal static async Task<IResult> HandleAsync(
        Guid wallId, ClaimsPrincipal user, HttpContext http, [FromServices] IScanViewService scans, CancellationToken ct)
    {
        if (user.IsNonDeviceApiKey() || await scans.GetAsync(wallId, ct) is not { } document)
        {
            return Results.NotFound();
        }

        var body = JsonSerializer.SerializeToUtf8Bytes(document, Json);
        var etag = $"\"{Convert.ToHexStringLower(SHA256.HashData(body))}\"";
        http.Response.Headers.CacheControl = AssetResponse.RevalidateCacheControl;
        http.Response.Headers.ETag = etag;
        http.Response.Headers.Vary = "Cookie";
        return ImageResponse.Matches(http.Request, etag)
            ? Results.StatusCode(StatusCodes.Status304NotModified)
            : Results.Bytes(body, "application/json");
    }
}
