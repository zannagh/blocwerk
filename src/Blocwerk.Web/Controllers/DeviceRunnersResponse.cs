// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Runners;

namespace Blocwerk.Web.Controllers;

/// <summary>The wall's "3D runners" card.</summary>
/// <param name="Enabled">False when runners are off on this server; the web then hides creating one.</param>
/// <param name="CanChangeRunners">False when this session may not create, revoke, share or approve runners.</param>
/// <param name="Runners">The runners that can serve the wall: its own, and other admins' shared ones.</param>
/// <param name="Jobs">The wall's GPU jobs that are waiting, running, or delivered and not installed yet.</param>
public sealed record DeviceRunnersResponse(
    bool Enabled,
    bool CanChangeRunners,
    IReadOnlyList<GpuRunnerInfo> Runners,
    IReadOnlyList<GpuJobInfo> Jobs);
