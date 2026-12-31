// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.OwnRunners;

namespace Blocwerk.Core.Runners;

/// <summary>"Only my own runners" as pages and the app show it.</summary>
public sealed partial class GpuJobQueue
{
    /// <summary>The wall's status. The caller has checked who may see the wall.</summary>
    public async Task<OwnRunnersOnlyStatus> OwnRunnersStatusAsync(Guid wallId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var own = Assignments(db).Where(s => s.Runner.Scope == RunnerScope.Owned);
        return await OwnRunnersOnlyStatus.ReadAsync(db, wallId, Now - options.OnlineWindow, own, ct);
    }
}
