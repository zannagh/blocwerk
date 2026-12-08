// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Redetect;

namespace Blocwerk.Web.State;

/// <summary>
/// Runs <see cref="PanelRedetectService.PlanAsync"/> in a scope of its own, with <see cref="RedetectActingUser"/> as its
/// current user: the request that asked for the plan has ended, so its user is handed over instead of read from it.
/// Every other dependency is the scope's, as the request's service would have it.
/// </summary>
public sealed class ScopedRedetectPlanner(IServiceScopeFactory scopes) : IRedetectPlanner
{
    /// <inheritdoc/>
    public async Task<PanelRedetectPlan> PlanAsync(User user, Guid wallId, Guid panelId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var service = ActivatorUtilities.CreateInstance<PanelRedetectService>(scope.ServiceProvider, new RedetectActingUser(user));
        return await service.PlanAsync(wallId, panelId, ct);
    }
}
