// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Redetect;

namespace Blocwerk.Web.State;

/// <summary>Makes a re-detect plan outside a request, as <paramref name="user"/>.</summary>
public interface IRedetectPlanner
{
    /// <summary>The plan of <see cref="IPanelRedetectService.PlanAsync"/>, run as <paramref name="user"/>.</summary>
    Task<PanelRedetectPlan> PlanAsync(User user, Guid wallId, Guid panelId, CancellationToken ct);
}
