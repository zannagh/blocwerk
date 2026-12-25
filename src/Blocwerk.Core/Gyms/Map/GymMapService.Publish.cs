// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms.Map;

/// <content>Publishing.</content>
public sealed partial class GymMapService
{
    /// <inheritdoc />
    public async Task<GymMapPublished> PublishAsync(Guid gymId, int revision, CancellationToken ct = default)
    {
        await using var write = await WriteAsync(gymId, ct);
        if (await write.StaleAsync(revision, ct) is { } stale)
        {
            return new GymMapPublished(false, stale.Revision, null, stale.ChangedBy, stale.ChangedAt);
        }

        var (db, plan) = (write.Db, write.Plan);
        var sections = await GymMapGymSections.LoadAsync(db, gymId, ct);
        var (map, changes) = await ChangedAsync(write, sections, ct);
        map = await GymMapSectionWrites.ApplyAsync(db, gymId, map, sections, write.User, ct);
        await GymMapBoulderWrites.ApplyAsync(db, gymId, map, write.User, ct);

        var number = (plan.PublishedNumber ?? 0) + 1;
        db.GymPlanVersions.Add(new GymPlanVersion
        {
            GymId = gymId,
            Number = number,
            Content = GymMapJson.Write(GymMapGymSections.Map(map, _ => true, s => s with { Name = null }) with { Removed = null }),
            Summary = GymMapChanges.Summary(changes),
            PublishedById = write.User.Id,
            PublishedAt = DateTimeOffset.UtcNow,
        });
        (plan.PublishedNumber, plan.Draft) = (number, null);
        plan.Revision++;
        db.GymLog.Add(new GymLogEntry { GymId = gymId, ActorId = write.User.Id, Type = GymLogType.MapPublished, Details = $"version {number}" });
        await db.GymPlanVersions.Where(v => v.GymId == gymId && v.Number <= number - MaxVersions).ExecuteDeleteAsync(ct);
        var floors = map.Floors.Select(f => f.Id).ToList();
        await db.GymPlanPictures.Where(p => p.GymId == gymId && !floors.Contains(p.FloorId)).ExecuteDeleteAsync(ct);
        await write.CommitAsync(ct);
        logger.LogInformation("Map version {Number} of gym {GymId} published by {UserId}", number, gymId, write.User.Id);
        var saved = await write.AnswerAsync(true, ct);
        return new GymMapPublished(true, saved.Revision, number, saved.ChangedBy, saved.ChangedAt);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymMapChange>> ChangesAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, _) = await OpenForPeopleAsync(gymId, ct);
        await using var held = db;
        if (await GymMapReads.PlanAsync(db, gymId, ct) is not { } plan)
        {
            return [];
        }

        var sections = await GymMapGymSections.LoadAsync(db, gymId, ct);
        return (await CompareAsync(db, plan, sections, hold: false, ct)).Changes;
    }

    // The draft as it is to be published, checked again, and what it changes; refused when that is nothing.
    private static async Task<(GymMapDocument Map, IReadOnlyList<GymMapChange> Changes)> ChangedAsync(
        GymMapWrite write, GymMapGymSections sections, CancellationToken ct)
    {
        var (map, changes) = await CompareAsync(write.Db, write.Plan, sections, hold: true, ct);
        return map is not null && changes.Count > 0 ? (map, changes) : throw new UserFacingException(NothingChangedMessage);
    }

    // hold: the boulders of removed sections are locked before they are counted, for the transaction that publishes.
    private static async Task<(GymMapDocument? Map, IReadOnlyList<GymMapChange> Changes)> CompareAsync(
        BlocwerkDbContext db, GymPlan plan, GymMapGymSections sections, bool hold, CancellationToken ct)
    {
        if (plan.Draft is null)
        {
            return (null, []);
        }

        // A section that was closed meanwhile is left as it is, with its boulders.
        var map = GymMapGymSections.Keeping(
            GymMapGymSections.Map(GymMapRules.Check(GymMapJson.Read(plan.Draft)), s => !sections.IsClosed(s.Id), s => s),
            r => !sections.IsClosed(r.SectionId));
        sections.EnsureRemovalsKnown(map);
        var published = await GymMapReads.VersionAsync(db, plan.GymId, plan.PublishedNumber, ct);
        published = published is null ? null : GymMapGymSections.Map(published, s => sections.IsOpen(s.Id), s => s);
        if (hold)
        {
            await GymMapBoulderWrites.LockAsync(db, GymMapBoulderWrites.Touched(map), ct);
        }

        var standing = await GymMapBoulderWrites.StandingAsync(db, map, ct);
        return (map, GymMapChanges.Between(published, map, sections.Names, standing));
    }
}
