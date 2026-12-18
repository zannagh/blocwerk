// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// The app's wall reads of the demo wall for a share link, beside the documents and the feed on the same
/// <c>/api/walls/{w}/…</c> routes and through the same gate (<see cref="FeedAccessGate"/>: the token, a member, or a device
/// key): read only, GET only, and the demo wall only (any other wall answers 404, as for a wrong token).
/// <list type="bullet">
/// <item><c>view3d</c>: whether the demo's 3D view opens, and the web's share-link 3D page to open in a web view.</item>
/// <item><c>leaderboard</c>: the demo's made-up climbers (<see cref="IProgressionService.GetDemoLeaderboardAsync"/>), with
/// no user id, avatar or volume.</item>
/// </list>
/// </summary>
/// <remarks>
/// The device-key routes (<c>/api/v1/walls/{w}/view3d</c>, <c>…/leaderboard</c>) stay members only. Limited per address, as
/// the documents are.
/// </remarks>
public static class ShareWallReadEndpoints
{
    /// <summary>The 3D status and page for a share link.</summary>
    public const string View3DRoute = "/api/walls/{wallId:guid}/view3d";

    /// <summary>The demo wall's leaderboard.</summary>
    public const string LeaderboardRoute = "/api/walls/{wallId:guid}/leaderboard";

    public static void MapShareWallReads(this WebApplication app)
    {
        app.MapGet(View3DRoute, View3DAsync)
            .RequireAuthorization(BlocwerkPolicies.PublicRead)
            .DenyApiKeyPrincipalsExceptDevices()
            .RequireDeviceKeySyncRateLimit()
            .RequireAnonymousReadRateLimit();
        app.MapGet(LeaderboardRoute, LeaderboardAsync)
            .RequireAuthorization(BlocwerkPolicies.PublicRead)
            .DenyApiKeyPrincipalsExceptDevices()
            .RequireDeviceKeySyncRateLimit()
            .RequireAnonymousReadRateLimit();
    }

    internal static async Task<IResult> View3DAsync(
        Guid wallId,
        [FromQuery] string? token,
        [FromQuery] Guid? boulder,
        HttpContext http,
        [FromServices] IWall3DViewService views,
        [FromServices] BlocwerkSettings settings,
        CancellationToken ct)
    {
        FeedRequestAccess.NoStore(http);
        if (string.IsNullOrEmpty(token) || !await MayReadDemoAsync(http, wallId, token, ct))
        {
            return Results.NotFound();
        }

        var status = await views.StatusAsync(wallId, ct);
        if (status == Wall3DViewStatus.NotFound)
        {
            return Results.NotFound();
        }

        var page = $"/walls/{wallId}/shared/{Uri.EscapeDataString(token)}/3d" + (boulder is { } b ? $"?boulder={b}" : string.Empty);
        return Results.Ok(new ShareView3DResponse(status.ToString(), status == Wall3DViewStatus.Ok ? PublicBaseUrl.Of(settings, http.Request) + page : null));
    }

    internal static async Task<IResult> LeaderboardAsync(
        Guid wallId,
        [FromQuery] string? token,
        HttpContext http,
        [FromServices] IProgressionService progression,
        CancellationToken ct)
    {
        FeedRequestAccess.NoStore(http);
        if (string.IsNullOrEmpty(token) || !await MayReadDemoAsync(http, wallId, token, ct))
        {
            return Results.NotFound();
        }

        var entries = await progression.GetDemoLeaderboardAsync(wallId, ct);
        return Results.Ok(entries
            .Select(e => new ShareLeaderboardEntry(e.DisplayName, e.HardestSendGrade, e.HardestSendScore, e.Score))
            .ToList());
    }

    /// <summary>True when the caller holds the wall's share token (or is granted it otherwise) and the wall is the demo.</summary>
    private static async Task<bool> MayReadDemoAsync(HttpContext http, Guid wallId, string token, CancellationToken ct)
    {
        // A token or a membership, never the public grant: a public reader gets no leaderboard here.
        if ((await FeedRequestAccess.ForWallAsync(http, wallId, token, ct)).Viewer is not { IsPublicReader: false })
        {
            return false;
        }

        await using var db = http.RequestServices.GetRequiredService<RootDbContextFactory>().CreateDbContext();
        return await DemoWallGuard.IsDemoAsync(db, wallId, ct);
    }
}
