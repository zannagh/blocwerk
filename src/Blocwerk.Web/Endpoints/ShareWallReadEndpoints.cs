// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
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
/// The app's wall reads for a share link, beside the documents and the feed on the same <c>/api/walls/{w}/…</c> routes
/// and through the same gate (<see cref="FeedAccessGate"/>: the token, a member, or a device key): read only, GET only.
/// <list type="bullet">
/// <item><c>view3d</c>: whether the wall's 3D view opens, and the web's share-link 3D page to open in a web view. Any
/// share link: that page is already open to every share link, so the route reveals nothing new.</item>
/// <item><c>leaderboard</c>: the demo wall's made-up climbers (<see cref="IProgressionService.GetDemoLeaderboardAsync"/>).
/// The demo only: on any other wall a share link sees no stats, as on the wall page.</item>
/// </list>
/// </summary>
/// <remarks>
/// The device-key routes (<c>/api/v1/walls/{w}/view3d</c>, <c>…/leaderboard</c>) stay members only; variants need no route
/// here (the boulders document carries the links) and their writes stay refused to a token. Limited per address, as the
/// documents are.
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
            .RequireAuthorization(BlocwerkPolicies.WallSync)
            .DenyApiKeyPrincipalsExceptDevices()
            .RequireDeviceKeySyncRateLimit()
            .RequireAnonymousReadRateLimit();
        app.MapGet(LeaderboardRoute, LeaderboardAsync)
            .RequireAuthorization(BlocwerkPolicies.WallSync)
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
        if (string.IsNullOrEmpty(token) || (await FeedRequestAccess.ForWallAsync(http, wallId, token, ct)).Viewer is null)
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
        [FromServices] RootDbContextFactory contexts,
        CancellationToken ct)
    {
        FeedRequestAccess.NoStore(http);
        if ((await FeedRequestAccess.ForWallAsync(http, wallId, token, ct)).Viewer is null)
        {
            return Results.NotFound();
        }

        await using (var db = contexts.CreateDbContext())
        {
            if (!await DemoWallGuard.IsDemoAsync(db, wallId, ct))
            {
                return Results.NotFound();
            }
        }

        var entries = await progression.GetDemoLeaderboardAsync(wallId, ct);
        return Results.Ok(entries
            .Select(e => new DeviceLeaderboardEntry(e.UserId, e.DisplayName, null, e.HardestSendGrade, e.HardestSendScore, e.Score, e.VolumeMinutes))
            .ToList());
    }
}
