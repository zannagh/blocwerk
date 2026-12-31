// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A wall's settings as the web wall settings card shows them, for the companion app.</summary>
/// <param name="Name">The wall's name.</param>
/// <param name="Description">Its description, or null.</param>
/// <param name="Angle">The overhang angle in degrees.</param>
/// <param name="UnderMaintenance">True while the wall is in update mode.</param>
/// <param name="MyRole">The caller's role: Member, Moderator or Admin (the owner is Admin).</param>
/// <param name="OwnerId">The wall's owner.</param>
/// <param name="PhotoSha">The wall photo's sha (read it as <c>/api/walls/{w}/a/{sha}</c>), or null.</param>
/// <param name="PanelCount">The live panels of the wall.</param>
/// <param name="AllowAnonymousKiosk">True when the wall's kiosk may set boulders without anybody picked.</param>
/// <param name="AllowKioskKeyboardShortcuts">True when the wall's kiosk takes keyboard shortcuts.</param>
/// <param name="ShowScanViewOnKiosk">True when the wall's kiosk shows the scan view (zoom and 3D magnifier).</param>
/// <param name="DeploymentRunnerOptOut">
/// True when the deployment's own 3D runner never works for the wall; null for a caller who is no admin of the wall.
/// </param>
/// <param name="UnderMaintenanceByMe">
/// True while the wall is in update mode and the caller is the admin who turned it on. The web shows the wall only to
/// that admin; everyone else, other admins included, gets "This wall is currently being updated".
/// </param>
/// <param name="InBetweenGrades">True when the wall's boulders can have a grade between two neighbours, such as "6B+/6C".</param>
/// <param name="OnlyOwnRunners">The wall's own "only my own runners" switch.</param>
/// <param name="OnlyOwnRunnersByGym">True when the wall's gym has that switch on; the wall's own cannot turn it off.</param>
/// <param name="WaitsForOwnRunner">True while queued work on the wall's photos waits for one of its own runners to come online.</param>
public sealed record DeviceWallSettingsResponse(
    string Name,
    string? Description,
    int Angle,
    bool UnderMaintenance,
    string MyRole,
    Guid OwnerId,
    string? PhotoSha,
    int PanelCount,
    bool AllowAnonymousKiosk,
    bool AllowKioskKeyboardShortcuts,
    bool ShowScanViewOnKiosk,
    bool UnderMaintenanceByMe,
    bool? DeploymentRunnerOptOut,
    bool InBetweenGrades,
    bool OnlyOwnRunners,
    bool OnlyOwnRunnersByGym,
    bool WaitsForOwnRunner);
