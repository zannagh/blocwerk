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
/// pieces (<see cref="ScanViewDocument"/>). Public visitors have a separate grant from <see cref="ScanViewAccess"/>.
/// A refusal and a wall without scan imagery give the same 404. Files are read through <see cref="AssetEndpoints"/>.
/// </summary>
public static class ScanViewEndpoint
{
    public const string Route = "/api/walls/{wallId:guid}/scan-view";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void MapScanView(this WebApplication app)
    {
        app.MapMethods(Route, [HttpMethods.Get, HttpMethods.Head], HandleAsync)
            .Produces<ScanViewDocument>(StatusCodes.Status200OK)
            .RequireAuthorization(BlocwerkPolicies.PublicRead)
            .DenyApiKeyPrincipalsExceptDevices()
            .RequireDeviceKeySyncRateLimit()
            .RequireAnonymousReadRateLimit();
    }

    internal static async Task<IResult> HandleAsync(
        Guid wallId, ClaimsPrincipal user, HttpContext http, [FromServices] IScanViewService scans, CancellationToken ct)
    {
        if (user.IsNonDeviceApiKey())
        {
            return Results.NotFound();
        }

        var document = await scans.GetAsync(wallId, ct);
        if (document is null && !user.IsApiKeyPrincipal() && !http.Request.Query.ContainsKey("token"))
        {
            document = await scans.GetPublicAsync(wallId, ct);
        }

        if (document is null)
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
