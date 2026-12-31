// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Jobs.Priority;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Runners;

/// <summary>A new job's place in the queue: by who asked for it (else its capture's creator) and its wall's and gym's owners (<see cref="JobPriority"/>).</summary>
public sealed partial class GpuJobQueue
{
    private async Task PlaceAsync(BlocwerkDbContext db, GpuJob job, CancellationToken ct)
    {
        var askedBy = await db.WallCaptures.IgnoreQueryFilters().AsNoTracking().Where(c => c.Id == job.CaptureId)
            .Select(c => (Guid?)c.CreatedByUserId).FirstOrDefaultAsync(ct);
        var priority = await JobPriorityLookup.ForAsync(db, job.WallId, JobAsker.Current ?? askedBy, ct);
        job.SortAt = JobPriority.SortAt(job.CreatedAt, priority, options.PriorityStep);
    }
}
