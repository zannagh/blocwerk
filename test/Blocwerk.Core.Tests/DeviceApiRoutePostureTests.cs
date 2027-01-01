// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The companion app's own routes under <c>/api/v1</c>: each one admits a linked device key only (the
/// <see cref="BlocwerkPolicies.DeviceApiKey"/> policy, which <see cref="DeviceKeySyncPolicyTests"/> shows refuses a plain
/// personal key, a wall key and a cookie), carries <see cref="DeviceKeyOnlyAttribute"/> (404 for any other caller, and
/// <c>no-store</c>), and is rate limited like the feed.
/// </summary>
public sealed class DeviceApiRoutePostureTests
{
    /// <summary>Every device-only controller route, as the route table spells it. A new one is added here on purpose.</summary>
    public static readonly IReadOnlyList<(string Method, string Route)> DeviceOnlyRoutes =
    [
        ("POST", "api/v1/me/ratings"),
        ("DELETE", "api/v1/me/ratings/{boulderId:guid}"),
        ("POST", "api/v1/me/favorites"),
        ("DELETE", "api/v1/me/favorites/{boulderId:guid}"),
        ("POST", "api/v1/me/projects"),
        ("DELETE", "api/v1/me/projects/{boulderId:guid}"),
        ("POST", "api/v1/me/comments"),
        ("DELETE", "api/v1/me/comments/{commentId:guid}"),
        ("GET", "api/v1/me/attention"),
        ("GET", "api/v1/me/attention/count"),
        ("GET", "api/v1/me/profile"),
        ("PATCH", "api/v1/me/profile"),
        ("GET", "api/v1/users/{userId:guid}"),
        ("GET", "api/v1/walls/{wallId:guid}/members"),
        ("GET", "api/v1/walls/{wallId:guid}/hold-links"),
        ("POST", "api/v1/walls/{wallId:guid}/hold-links"),
        ("DELETE", "api/v1/walls/{wallId:guid}/hold-links/{holdAId:guid}/{holdBId:guid}"),
        ("PUT", "api/v1/walls/{wallId:guid}/hold-links/finalized"),
        ("GET", "api/v1/walls/{wallId:guid}/linked-hold-winner"),
        ("PUT", "api/v1/walls/{wallId:guid}/linked-hold-winner"),
        ("GET", "api/v1/walls/{wallId:guid}/hold-link-suggestions"),
        ("POST", "api/v1/walls/{wallId:guid}/hold-link-suggestions/link"),
        ("POST", "api/v1/walls/{wallId:guid}/hold-link-suggestions/reject"),
        ("DELETE", "api/v1/walls/{wallId:guid}/members/{userId:guid}"),
        ("POST", "api/v1/walls/{wallId:guid}/leave"),
        ("POST", "api/v1/walls/{wallId:guid}/invite-link"),
        ("POST", "api/v1/walls/{wallId:guid}/invite-link/rotate"),
        ("POST", "api/v1/walls/{wallId:guid}/visit-links"),
        ("POST", "api/v1/join/{token}"),
        ("GET", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/attempts"),
        ("GET", "api/v1/walls/{wallId:guid}/gallery"),
        ("POST", "api/v1/walls/{wallId:guid}/gallery"),
        ("DELETE", "api/v1/walls/{wallId:guid}/gallery/{imageId:guid}"),
        ("GET", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/beta-videos"),
        ("POST", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/beta-videos"),
        ("DELETE", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/beta-videos/{videoId:guid}"),
        ("GET", "api/v1/beta-videos/{videoId:guid}"),
        ("GET", "api/v1/beta-videos/{videoId:guid}/thumbnail"),
        ("GET", "api/v1/beta-videos/{videoId:guid}/hls/{*path}"),
        ("GET", "api/v1/join/{token}"),
        ("PATCH", "api/v1/me/progression"),
        ("PATCH", "api/v1/me/activities/{activityId:guid}"),
        ("DELETE", "api/v1/me/activities/{activityId:guid}"),
        ("PUT", "api/v1/me/activities/{activityId:guid}/effort"),
        ("PUT", "api/v1/me/activities/{activityId:guid}/rating"),
        ("GET", "api/v1/me/health"),
        ("PUT", "api/v1/me/health"),
        ("PUT", "api/v1/me/health/ratings-count"),
        ("GET", "api/v1/me/effort-statistics"),
        ("GET", "api/v1/me/activities/sync"),
        ("PUT", "api/v1/me/activities/{activityId:guid}/time"),
        ("DELETE", "api/v1/me/activities/{activityId:guid}/time"),
        ("POST", "api/v1/me/sessions/{sessionId:guid}/finish"),
        ("PUT", "api/v1/me/sessions/{sessionId:guid}/project"),
        ("POST", "api/v1/me/sessions/{sessionId:guid}/keep"),
        ("GET", "api/v1/me/days/{date}"),
        ("PUT", "api/v1/me/avatar"),
        ("DELETE", "api/v1/me/avatar"),
        ("POST", "api/v1/me/apple"),
        ("DELETE", "api/v1/me/apple"),
        ("PUT", "api/v1/me/devices/apns"),
        ("DELETE", "api/v1/me/devices/apns"),
        ("GET", "api/v1/walls/{wallId:guid}/view3d"),
        ("POST", "api/v1/walls/{wallId:guid}/view3d/session"),
        ("GET", "api/v1/walls/{wallId:guid}/panels/{panelId:guid}/crop"),
        ("POST", "api/v1/walls/{wallId:guid}/panels/{panelId:guid}/crop/preview"),
        ("PUT", "api/v1/walls/{wallId:guid}/panels/{panelId:guid}/crop"),
        ("DELETE", "api/v1/walls/{wallId:guid}/panels/{panelId:guid}/crop"),
        ("POST", "api/v1/walls/{wallId:guid}/holds/merge/preview"),
        ("POST", "api/v1/walls/{wallId:guid}/holds/merge"),
        ("POST", "api/v1/walls/{wallId:guid}/holds/{holdId:guid}/split/preview"),
        ("POST", "api/v1/walls/{wallId:guid}/holds/{holdId:guid}/split"),
        ("POST", "api/v1/walls/{wallId:guid}/holds/tools/{batchId:guid}/undo"),
        ("POST", "api/v1/walls/{wallId:guid}/holds/{holdId:guid}/make-actual"),
        ("POST", "api/v1/walls/{wallId:guid}/holds/join-virtual"),
        ("GET", "api/v1/walls/{wallId:guid}/border"),
        ("PUT", "api/v1/walls/{wallId:guid}/border"),
        ("GET", "api/v1/hold-products/manufacturers"),
        ("GET", "api/v1/hold-products"),
        ("GET", "api/v1/hold-products/{productId:guid}"),
        ("GET", "api/v1/walls/{wallId:guid}/hold-products/{productId:guid}"),
        ("PUT", "api/v1/walls/{wallId:guid}/hold-products/{productId:guid}/model"),
        ("DELETE", "api/v1/walls/{wallId:guid}/hold-products/{productId:guid}/model"),
        ("POST", "api/v1/walls/{wallId:guid}/hold-products"),
        ("POST", "api/v1/walls/{wallId:guid}/boulders"),
        ("PUT", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}"),
        ("GET", "api/v1/walls/{wallId:guid}/start-again"),
        ("POST", "api/v1/walls/{wallId:guid}/start-again"),
        ("GET", "api/v1/walls/{wallId:guid}/boulder-styles"),
        ("POST", "api/v1/walls/{wallId:guid}/boulder-styles"),
        ("PUT", "api/v1/walls/{wallId:guid}/boulder-styles/{flag:int}"),
        ("GET", "api/v1/walls/{wallId:guid}/hold-types"),
        ("POST", "api/v1/walls/{wallId:guid}/hold-types"),
        ("PUT", "api/v1/walls/{wallId:guid}/hold-types/{flag:int}"),
        ("GET", "api/v1/walls/{wallId:guid}/settings"),
        ("PATCH", "api/v1/walls/{wallId:guid}/settings"),
        ("GET", "api/v1/walls/{wallId:guid}/public"),
        ("PUT", "api/v1/walls/{wallId:guid}/public"),
        ("PUT", "api/v1/walls/{wallId:guid}/public/leaderboard"),
        ("GET", "api/v1/walls/{wallId:guid}/access-requests"),
        ("POST", "api/v1/walls/{wallId:guid}/access-requests"),
        ("GET", "api/v1/walls/{wallId:guid}/access-requests/pending"),
        ("POST", "api/v1/walls/{wallId:guid}/access-requests/{requestId:guid}/decision"),
        ("GET", "api/v1/walls/{wallId:guid}/access-requests/blocked"),
        ("POST", "api/v1/walls/{wallId:guid}/access-requests/{requestId:guid}/unblock"),
        ("POST", "api/v1/gyms"),
        ("GET", "api/v1/gyms/mine"),
        ("GET", "api/v1/gyms/requests"),
        ("POST", "api/v1/gyms/requests"),
        ("DELETE", "api/v1/gyms/requests/{requestId:guid}"),
        ("GET", "api/v1/gyms/claims"),
        ("POST", "api/v1/gyms/{gymId:guid}/claims"),
        ("DELETE", "api/v1/gyms/claims/{claimId:guid}"),
        ("PUT", "api/v1/gyms/{gymId:guid}"),
        ("GET", "api/v1/gyms/{gymId:guid}/members"),
        ("PUT", "api/v1/gyms/{gymId:guid}/members/{userId:guid}"),
        ("DELETE", "api/v1/gyms/{gymId:guid}/members/{userId:guid}"),
        ("GET", "api/v1/gyms/{gymId:guid}/walls"),
        ("GET", "api/v1/gyms/{gymId:guid}/map"),
        ("GET", "api/v1/gyms/{gymId:guid}/day"),
        ("GET", "api/v1/gyms/{gymId:guid}/setting-plan"),
        ("PUT", "api/v1/gyms/{gymId:guid}/setting-plan"),
        ("POST", "api/v1/gyms/{gymId:guid}/setting-plan/clear"),
        ("PUT", "api/v1/gyms/{gymId:guid}/setting-plan/usual-finish"),
        ("PUT", "api/v1/gyms/{gymId:guid}/favourite"),
        ("POST", "api/v1/gyms/{gymId:guid}/walls"),
        ("GET", "api/v1/walls/{wallId:guid}/gym"),
        ("DELETE", "api/v1/walls/{wallId:guid}/gym"),
        ("GET", "api/v1/gyms/{gymId:guid}/invitations"),
        ("POST", "api/v1/gyms/{gymId:guid}/invitations"),
        ("DELETE", "api/v1/gyms/{gymId:guid}/invitations/{invitationId:guid}"),
        ("POST", "api/v1/gyms/invitations/open"),
        ("POST", "api/v1/gyms/invitations/accept"),
        ("GET", "api/v1/gyms/{gymId:guid}/reports"),
        ("POST", "api/v1/gyms/{gymId:guid}/reports/{reportId:guid}/dismiss"),
        ("POST", "api/v1/gyms/{gymId:guid}/reports/{reportId:guid}/remove"),
        ("POST", "api/v1/gyms/{gymId:guid}/reports/{reportId:guid}/bar"),
        ("GET", "api/v1/gyms/{gymId:guid}/bars"),
        ("POST", "api/v1/gyms/{gymId:guid}/bars"),
        ("DELETE", "api/v1/gyms/{gymId:guid}/bars/{barId:guid}"),
        ("POST", "api/v1/gyms/{gymId:guid}/bars/{barId:guid}/take-down"),
        ("PUT", "api/v1/gyms/{gymId:guid}/climbers-add-boulders"),
        ("GET", "api/v1/gyms/{gymId:guid}/map-filter"),
        ("PUT", "api/v1/gyms/{gymId:guid}/map-filter"),
        ("DELETE", "api/v1/gyms/{gymId:guid}/map-filter"),
        ("GET", "api/v1/gyms/{gymId:guid}/sections"),
        ("GET", "api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}/boulders"),
        ("GET", "api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}/grade-disputes"),
        ("GET", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}"),
        ("GET", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/comments"),
        ("GET", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/beta-videos"),
        ("POST", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/beta-videos"),
        ("DELETE", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/beta-videos/{videoId:guid}"),
        ("GET", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/grade-vote"),
        ("PUT", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/grade-vote"),
        ("DELETE", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/grade-vote"),
        ("POST", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/grade-vote/decide"),
        ("GET", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/grade-discussion"),
        ("POST", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/grade-discussion"),
        ("DELETE", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/grade-discussion/messages/{messageId:guid}"),
        ("GET", "api/v1/gyms/{gymId:guid}/sections/closed"),
        ("GET", "api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}/boulders/similar"),
        ("POST", "api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}/boulders"),
        ("PUT", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}"),
        ("POST", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/archive"),
        ("POST", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/bring-back"),
        ("POST", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/bring-back-all"),
        ("PUT", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/styles"),
        ("PUT", "api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/styles/hidden"),
        ("POST", "api/v1/gyms/{gymId:guid}/sections"),
        ("PUT", "api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}"),
        ("POST", "api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}/close"),
        ("POST", "api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}/open"),
        ("POST", "api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}/reset"),
        ("POST", "api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}/undo-reset"),
        ("POST", "api/v1/gyms/{gymId:guid}/sessions"),
        ("POST", "api/v1/gyms/{gymId:guid}/sessions/{sessionId:guid}/finish"),
        ("POST", "api/v1/gyms/{gymId:guid}/sessions/{sessionId:guid}/keep"),
        ("GET", "api/v1/gyms/sessions/active"),
        ("POST", "api/v1/me/sessions/grades"),
        ("GET", "api/v1/sessions/active"),
        ("GET", "api/v1/walls/{wallId:guid}/update-undo"),
        ("POST", "api/v1/walls/{wallId:guid}/update-undo"),
        ("POST", "api/v1/walls/{wallId:guid}/kiosk/pairings"),
        ("GET", "api/v1/walls/{wallId:guid}/kiosk/me"),
        ("PUT", "api/v1/walls/{wallId:guid}/kiosk/me"),
        ("DELETE", "api/v1/walls/{wallId:guid}/kiosk/me"),
        ("PUT", "api/v1/walls/{wallId:guid}/photo"),
        ("PUT", "api/v1/walls/{wallId:guid}/members/{userId:guid}/role"),
        ("PUT", "api/v1/walls/{wallId:guid}/in-between-grades"),
        ("GET", "api/v1/walls/{wallId:guid}/earlier-photos"),
        ("DELETE", "api/v1/walls/{wallId:guid}/earlier-photos/{kind}/{id:guid}"),
        ("GET", "api/v1/walls/{wallId:guid}/scan-mode"),
        ("PUT", "api/v1/walls/{wallId:guid}/scan-mode"),
        ("DELETE", "api/v1/walls/{wallId:guid}/scans/{scanId:guid}"),
        ("GET", "api/v1/walls/{wallId:guid}/scans/{scanId:guid}/process"),
        ("GET", "api/v1/walls/{wallId:guid}/scans/{scanId:guid}/proposed-model"),
        ("POST", "api/v1/walls/{wallId:guid}/scans/{scanId:guid}/proposed-model/confirm"),
        ("POST", "api/v1/walls/{wallId:guid}/scans/{scanId:guid}/proposed-model/discard"),
        ("DELETE", "api/v1/walls/{wallId:guid}"),
        ("GET", "api/v1/walls/{wallId:guid}/runners"),
        ("GET", "api/v1/walls/{wallId:guid}/progress"),
        ("GET", "api/v1/walls/{wallId:guid}/standing"),
        ("GET", "api/v1/walls/{wallId:guid}/standing/recognition"),
        ("POST", "api/v1/walls/{wallId:guid}/standing/retry-photo"),
        ("PUT", "api/v1/walls/{wallId:guid}/runners/{runnerId:guid}/approval"),
        ("DELETE", "api/v1/runners/{runnerId:guid}"),
        ("PUT", "api/v1/runners/{runnerId:guid}/shared"),
        ("GET", "api/v1/runners/{runnerId:guid}/walls"),
        ("PUT", "api/v1/runners/{runnerId:guid}/walls/{wallId:guid}"),
        ("GET", "api/v1/walls/{wallId:guid}/activity"),
        ("GET", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/activity"),
        ("GET", "api/v1/walls/{wallId:guid}/leaderboard"),
        ("GET", "api/v1/walls/{wallId:guid}/temperature"),
        ("GET", "api/v1/walls/{wallId:guid}/look-over"),
        ("POST", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/publish"),
        ("POST", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/archive"),
        ("POST", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/unarchive"),
        ("POST", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/confirm-review"),
        ("GET", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/grade-proposal"),
        ("POST", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/grade-proposal"),
        ("POST", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/grade-proposal/{proposalId:guid}/accept"),
        ("POST", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/grade-proposal/{proposalId:guid}/reject"),
        ("GET", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/grade-vote"),
        ("PUT", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/grade-vote"),
        ("DELETE", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/grade-vote"),
        ("POST", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/grade-vote/decide"),
        ("GET", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/grade-discussion"),
        ("POST", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/grade-discussion"),
        ("DELETE", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/grade-discussion/messages/{messageId:guid}"),
        ("PUT", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/parent"),
        ("PUT", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/variants"),
        ("GET", "api/v1/walls/{wallId:guid}/boulder-meta"),
        ("GET", "api/v1/walls/{wallId:guid}/grade-disputes"),
        ("GET", "api/v1/walls/{wallId:guid}/panels/{panelId:guid}/holds"),
        ("POST", "api/v1/walls/{wallId:guid}/panels/{panelId:guid}/holds/batch"),
        ("GET", "api/v1/walls/{wallId:guid}/panels/{panelId:guid}/redetect"),
        ("POST", "api/v1/walls/{wallId:guid}/panels/{panelId:guid}/redetect"),
        ("GET", "api/v1/walls/{wallId:guid}/panels/{panelId:guid}/redetect/{planId:guid}"),
        ("POST", "api/v1/walls/{wallId:guid}/panels/{panelId:guid}/redetect/{planId:guid}/apply"),
        ("DELETE", "api/v1/walls/{wallId:guid}/panels/{panelId:guid}/redetect/{planId:guid}"),
        ("GET", "api/v1/me/security"),
        ("POST", "api/v1/me/terms"),
        ("GET", "api/v1/me/public-wall-notice"),
        ("POST", "api/v1/me/public-wall-notice/seen"),
        ("GET", "api/v1/me/wall-training"),
        ("POST", "api/v1/me/wall-training/notice"),
        ("POST", "api/v1/me/wall-training/projects"),
        ("GET", "api/v1/me/wall-training/projects/{projectId:guid}"),
        ("PATCH", "api/v1/me/wall-training/projects/{projectId:guid}"),
        ("PUT", "api/v1/me/wall-training/projects/{projectId:guid}/rights"),
        ("DELETE", "api/v1/me/wall-training/projects/{projectId:guid}"),
        ("GET", "api/v1/me/wall-training/projects/{projectId:guid}/preview"),
        ("GET", "api/v1/me/wall-training/projects/{projectId:guid}/versions"),
        ("POST", "api/v1/me/wall-training/projects/{projectId:guid}/edit-again"),
        ("POST", "api/v1/me/wall-training/projects/{projectId:guid}/withdraw"),
        ("GET", "api/v1/me/wall-training/projects/{projectId:guid}/recognition"),
        ("GET", "api/v1/me/wall-training/projects/{projectId:guid}/draft"),
        ("PUT", "api/v1/me/wall-training/projects/{projectId:guid}/draft"),
        ("PUT", "api/v1/me/wall-training/projects/{projectId:guid}/areas"),
        ("PUT", "api/v1/me/wall-training/projects/{projectId:guid}/holds/{holdId:guid}/right"),
        ("POST", "api/v1/me/wall-training/projects/{projectId:guid}/detect-again"),
        ("GET", "api/v1/me/wall-training/projects/{projectId:guid}/confirm-check"),
        ("POST", "api/v1/me/wall-training/projects/{projectId:guid}/confirm"),
        ("POST", "api/v1/me/wall-training/projects/{projectId:guid}/holds/merge/preview"),
        ("POST", "api/v1/me/wall-training/projects/{projectId:guid}/holds/merge"),
        ("POST", "api/v1/me/wall-training/projects/{projectId:guid}/holds/{holdId:guid}/split/preview"),
        ("POST", "api/v1/me/wall-training/projects/{projectId:guid}/holds/{holdId:guid}/split"),
        ("POST", "api/v1/me/wall-training/projects/{projectId:guid}/holds/tools/{batchId:guid}/undo"),
        ("GET", "api/v1/walls/{wallId:guid}/training"),
        ("PUT", "api/v1/walls/{wallId:guid}/training"),
        ("DELETE", "api/v1/walls/{wallId:guid}/training"),
        ("GET", "api/v1/walls/{wallId:guid}/training/offer"),
        ("POST", "api/v1/walls/{wallId:guid}/training/photos"),
        ("POST", "api/v1/walls"),
        ("GET", "api/v1/walls/allowance"),
        ("POST", "api/v1/walls/requests"),
        ("GET", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/revise-prefill"),
        ("GET", "api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/then"),
        ("GET", "api/v1/walls/{wallId:guid}/generations/{generation:int}/panels"),
        ("POST", "api/v1/reports"),
        ("GET", "api/v1/walls/{wallId:guid}/reports"),
        ("POST", "api/v1/walls/{wallId:guid}/reports/{reportId:guid}/dismiss"),
        ("POST", "api/v1/walls/{wallId:guid}/reports/{reportId:guid}/remove"),
        ("DELETE", "api/v1/walls/{wallId:guid}/comments/{commentId:guid}"),
        ("GET", "api/v1/admin/reports"),
        ("POST", "api/v1/admin/reports/{reportId:guid}/dismiss"),
        ("POST", "api/v1/admin/reports/{reportId:guid}/remove"),
        ("POST", "api/v1/admin/users/{userId:guid}/suspend"),
        ("POST", "api/v1/admin/users/{userId:guid}/unsuspend"),
        ("GET", "api/v1/me/blocks"),
        ("PUT", "api/v1/me/blocks/{userId:guid}"),
        ("DELETE", "api/v1/me/blocks/{userId:guid}"),
    ];

    /// <summary>The routes a personal key reaches too, once its owner allowed it to log climbs. Nothing else is added lightly.</summary>
    public static readonly IReadOnlyList<(string Method, string Route)> LoggingRoutes =
    [
        ("GET", "api/v1/gyms"),
        ("GET", "api/v1/gyms/search"),
        ("GET", "api/v1/gyms/climbed-in"),
        ("GET", "api/v1/gyms/{gymId:guid}"),
        ("GET", "api/v1/gyms/{gymId:guid}/ascents"),
        ("POST", "api/v1/gyms/{gymId:guid}/ascents"),
        ("DELETE", "api/v1/gyms/{gymId:guid}/ascents/{ascentId:guid}"),
        ("GET", "api/v1/me/gym-ascents"),
        ("DELETE", "api/v1/me/gym-ascents/{ascentId:guid}"),
        ("PUT", "api/v1/me/gym-ascents/{ascentId:guid}/time"),
        ("GET", "api/v1/me/grade-ascents"),
        ("POST", "api/v1/me/grade-ascents"),
        ("DELETE", "api/v1/me/grade-ascents/{ascentId:guid}"),
        ("POST", "api/v1/me/sessions/past"),
        ("POST", "api/v1/me/sessions/past/open"),
        ("GET", "api/v1/me/sessions/logging"),
        ("POST", "api/v1/me/sessions/{sessionId:guid}/finish-logging"),
        ("PUT", "api/v1/me/sessions/{sessionId:guid}/time"),
    ];

    public static TheoryData<string, string, bool> Routes()
    {
        var data = new TheoryData<string, string, bool>();
        foreach (var (method, route) in DeviceOnlyRoutes)
        {
            data.Add(method, route, false);
        }

        foreach (var (method, route) in LoggingRoutes)
        {
            data.Add(method, route, true);
        }

        return data;
    }

    /// <summary>The list above is complete: no other route carries the policy or the filter.</summary>
    [Fact]
    public void OnlyTheseRoutes_TakeAPersonalKeyThatMayLog()
    {
        var open = ApiSurfaceAuthorizationTests.AllEndpoints()
            .Where(e => e.Metadata.GetMetadata<LoggingKeyOnlyAttribute>() is not null
                || e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == BlocwerkPolicies.LoggingApiKey))
            .SelectMany(e => e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Select(m => (m, e.RoutePattern.RawText!)));

        Assert.Equal(LoggingRoutes.Order(), open.Order());
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public void EachRoute_IsForItsKeysOnly_RateLimited_AndNeverCached(string method, string route, bool logging)
    {
        var endpoint = Assert.Single(ApiSurfaceAuthorizationTests.AllEndpoints().Where(e =>
            e.RoutePattern.RawText == route
            && e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains(method) == true));

        Assert.True(ApiKeySurface.Covers(new PathString("/" + route)));
        Assert.Equal(logging ? BlocwerkPolicies.LoggingApiKey : BlocwerkPolicies.DeviceApiKey, endpoint.Metadata.GetMetadata<IAuthorizeData>()?.Policy);
        Assert.Equal(logging, endpoint.Metadata.GetMetadata<LoggingKeyOnlyAttribute>() is not null);
        Assert.Equal(!logging, endpoint.Metadata.GetMetadata<DeviceKeyOnlyAttribute>() is not null);

        // A read takes the key's sync bucket (or, for the older routes, the feed's); a write takes the key's own write
        // bucket and not the per-address one.
        if (method == "GET")
        {
            Assert.True(
                endpoint.Metadata.GetMetadata<DeviceKeySyncRateLimitAttribute>() is not null
                || endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == FeedEndpoints.RateLimitPolicy);
            Assert.Null(endpoint.Metadata.GetMetadata<DeviceKeyWriteRateLimitAttribute>());
        }
        else
        {
            Assert.Null(endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>());
            Assert.NotNull(endpoint.Metadata.GetMetadata<DeviceKeyWriteRateLimitAttribute>());
        }
    }

    [Fact]
    public void TheFilter_Answers404ToAPlainKeyAWallKeyAndACookie_AndNoStoreToEveryone()
    {
        Assert.IsType<NotFoundResult>(Filter(DeviceKeyTestPrincipals.Plain(), out var plain));
        Assert.IsType<NotFoundResult>(Filter(DeviceKeyTestPrincipals.Wall(), out _));
        Assert.IsType<NotFoundResult>(Filter(FeedRouteFixture.SignedIn(), out _));
        Assert.Null(Filter(DeviceKeyTestPrincipals.Device(), out var device));
        Assert.Equal("no-store", plain.Response.Headers.CacheControl.ToString());
        Assert.Equal("no-store", device.Response.Headers.CacheControl.ToString());
    }

    private static IActionResult? Filter(System.Security.Claims.ClaimsPrincipal user, out HttpContext http)
    {
        http = new DefaultHttpContext { User = user };
        var action = new ActionContext(http, new RouteData(), new ControllerActionDescriptor());
        var context = new ActionExecutingContext(action, [], new Dictionary<string, object?>(), controller: new object());
        new DeviceKeyOnlyAttribute().OnActionExecuting(context);
        return context.Result;
    }
}
