// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Map;

/// <content>The draft.</content>
public sealed partial class GymMapService
{
    /// <inheritdoc />
    public async Task<GymMapDraft> DraftAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, _) = await OpenForPeopleAsync(gymId, ct);
        await using var held = db;
        var plan = await GymMapReads.PlanAsync(db, gymId, ct);
        var sections = await GymMapGymSections.LoadAsync(db, gymId, ct);
        var published = await GymMapReads.VersionAsync(db, gymId, plan?.PublishedNumber, ct);
        published = published is null ? null : sections.AsDraft(published);
        var draft = plan?.Draft is { } json ? sections.AsDraft(GymMapJson.Read(json)) : null;
        var open = await db.Walls.IgnoreQueryFilters()
            .Where(w => w.GymId == gymId && w.Kind == WallKind.Section && w.IsActive)
            .OrderBy(w => w.Name).ThenBy(w => w.Id)
            .Select(w => new GymMapOpenSection(w.Id, w.Name, db.Boulders.Count(b => b.WallId == w.Id && !b.IsArchived && !b.IsDraft)))
            .ToListAsync(ct);
        return new GymMapDraft(
            draft ?? published ?? Empty(),
            plan?.Revision ?? 0,
            draft is not null && GymMapChanges.Between(published, draft, sections.Names).Count > 0,
            await GymMapReads.NameAsync(db, gymId, plan?.DraftById, ct),
            plan?.DraftAt,
            plan?.PublishedNumber,
            open);
    }

    /// <inheritdoc />
    public async Task<GymMapSaved> SaveDraftAsync(Guid gymId, GymMapDocument document, int revision, CancellationToken ct = default)
    {
        await using var write = await WriteAsync(gymId, ct);
        var map = GymMapRules.Check(document);
        if (await write.StaleAsync(revision, ct) is { } stale)
        {
            return stale;
        }

        // A name that is the section's own is no rename, and would undo a later one.
        var sections = await GymMapGymSections.LoadAsync(write.Db, gymId, ct);
        sections.EnsureRemovalsKnown(map);
        var draft = GymMapGymSections.Keeping(
            GymMapGymSections.Map(map, _ => true, s => s.Name == sections.NameOf(s.Id) ? s with { Name = null } : s),
            r => sections.IsOpen(r.SectionId));
        return await write.StoreDraftAsync(GymMapJson.Write(draft), ct);
    }

    /// <inheritdoc />
    public async Task<GymMapSaved> DiscardDraftAsync(Guid gymId, int revision, CancellationToken ct = default)
    {
        await using var write = await WriteAsync(gymId, ct);
        if (await write.StaleAsync(revision, ct) is { } stale)
        {
            return stale;
        }

        // Without a draft nothing changes, and nobody is named for it.
        return write.Plan.Draft is null ? await write.AnswerAsync(true, ct) : await write.StoreDraftAsync(null, ct);
    }

    /// <inheritdoc />
    public async Task<GymMapSaved> RestoreAsync(Guid gymId, int number, int revision, CancellationToken ct = default)
    {
        await using var write = await WriteAsync(gymId, ct);
        if (await write.StaleAsync(revision, ct) is { } stale)
        {
            return stale;
        }

        var map = await GymMapReads.VersionAsync(write.Db, gymId, number, ct) ?? throw new UserFacingException(NoVersionMessage);
        var sections = await GymMapGymSections.LoadAsync(write.Db, gymId, ct);
        return await write.StoreDraftAsync(GymMapJson.Write(sections.AsDraft(map)), ct);
    }

    // What a gym without a map begins with.
    internal static GymMapDocument Empty(Guid? floorId = null) =>
        new([new GymMapFloor(floorId ?? Guid.NewGuid(), "Ground floor", 20, 20, null, [], [], [])]);
}
