// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Blocwerk.Core.Gyms.Map;

/// <summary>A change of the draft in progress: the gym's row is held, and the person was asked about after that.</summary>
internal sealed class GymMapWrite(BlocwerkDbContext db, IDbContextTransaction transaction, User user, GymPlan plan) : IAsyncDisposable
{
    public BlocwerkDbContext Db => db;

    public User User => user;

    public GymPlan Plan => plan;

    /// <summary>The answer when the draft is not at <paramref name="revision"/> any more, else null.</summary>
    public async Task<GymMapSaved?> StaleAsync(int revision, CancellationToken ct) =>
        plan.Revision == revision ? null : await AnswerAsync(false, ct);

    /// <summary>Where the draft stands, and who was there last: whoever published it, if that came after its last change.</summary>
    public async Task<GymMapSaved> AnswerAsync(bool stored, CancellationToken ct)
    {
        var version = await db.GymPlanVersions.Where(v => v.GymId == plan.GymId && v.Number == plan.PublishedNumber)
            .Select(v => new { v.PublishedById, v.PublishedAt }).FirstOrDefaultAsync(ct);
        var (who, at) = version is not null && (plan.DraftAt is null || version.PublishedAt >= plan.DraftAt)
            ? (version.PublishedById, version.PublishedAt)
            : (plan.DraftById, plan.DraftAt);
        return new GymMapSaved(stored, plan.Revision, await GymMapReads.NameAsync(db, plan.GymId, who, ct), at);
    }

    /// <summary>Counts the change of the draft and names who made it.</summary>
    public async Task<GymMapSaved> StoreDraftAsync(string? draft, CancellationToken ct)
    {
        (plan.Draft, plan.DraftById, plan.DraftAt) = (draft, user.Id, DateTimeOffset.UtcNow);
        plan.Revision++;
        await CommitAsync(ct);
        return await AnswerAsync(true, ct);
    }

    public async Task CommitAsync(CancellationToken ct)
    {
        if (db.Entry(plan).State == EntityState.Detached)
        {
            db.GymPlans.Add(plan);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        await transaction.DisposeAsync();
        await db.DisposeAsync();
    }
}
