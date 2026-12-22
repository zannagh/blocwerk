// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Recognition;

/// <summary>
/// The one notice to a wall's admins that the server's own runner works on its photos: nobody of the wall chose that
/// machine, unlike the wall's own and approved runners.
/// </summary>
public sealed partial class RecognitionQueue
{
    /// <summary>
    /// Tells the admins of <paramref name="wallId"/> when the deployment runner has taken a job of its photos for the first
    /// time. Only the update that stamps <see cref="Wall.DeploymentRunnerNoticeAt"/> sends it, so it goes out once per wall.
    /// A notice that fails never costs the runner its job.
    /// </summary>
    private async Task TellAdminsOnceAsync(BlocwerkDbContext db, GpuRunner runner, Guid wallId)
    {
        if (notifications is null || runner.Scope != RunnerScope.Deployment)
        {
            return;
        }

        try
        {
            var now = Now;

            // Not the caller's token: the job is taken, and a runner that hangs up now must not lose the admins their notice.
            var stamped = await db.Walls.IgnoreQueryFilters()
                .Where(w => w.Id == wallId && w.DeploymentRunnerNoticeAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(w => w.DeploymentRunnerNoticeAt, now), CancellationToken.None);
            if (stamped == 1)
            {
                await notifications.NotifyServerRunnerStartedAsync(wallId);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not tell the admins of wall {WallId} about the server's own runner", wallId);
        }
    }
}
