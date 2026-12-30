// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>
/// Answer of <c>GET /api/v1/me/wall-training</c>: whether the caller sees Wall Training (switched on, or still holding
/// projects), whether they may add work, and their quota and projects. Not visible: no usage, no projects.
/// </summary>
/// <param name="Visible">Wall Training shows for this account.</param>
/// <param name="Enabled">An administrator switched it on: uploads and edits are allowed.</param>
/// <param name="Usage">The quota, while visible.</param>
/// <param name="Projects">The caller's projects, newest first.</param>
/// <param name="Notice">What the caller has to read before their first upload; null once they read it.</param>
public sealed record DeviceTrainingOverview(
    bool Visible,
    bool Enabled,
    DeviceTrainingUsage? Usage,
    IReadOnlyList<DeviceTrainingItem> Projects,
    DeviceTrainingNotice? Notice = null);
