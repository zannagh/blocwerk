// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Plan;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// The gyms, their open sections, what stands there and the published map, for somebody without an account. It knows no person
/// and writes nothing. Sections, boulders, levels and plans are closed to a public-only context by its query filters, so those queries
/// lift them and each states every condition itself; only projected values leave the database. With the instance switch off
/// there is no answer and no query.
/// </summary>
public sealed partial class PublicGymReader(PublicOnlyDbContextFactory contexts)
{
    /// <summary>The gyms on one page.</summary>
    public const int PageSize = 50;

    /// <summary>One page of the gyms that are not hidden, by name.</summary>
    public async Task<PublicGymList?> GymsAsync(int page, CancellationToken ct = default)
    {
        if (contexts.Closed)
        {
            return null;
        }

        page = Math.Clamp(page, 0, GymService.MaxPage);
        await using var db = contexts.CreateDbContext();

        // One more than the page, to know whether another follows.
        var rows = await db.Gyms.Where(g => !g.IsHidden).OrderBy(g => g.Name).ThenBy(g => g.Id).Skip(page * PageSize).Take(PageSize + 1)
            .Select(g => new PublicGym(g.Id, g.Name, g.Address))
            .ToListAsync(ct);
        return new PublicGymList(rows.Take(PageSize).ToList(), rows.Count > PageSize && page < GymService.MaxPage ? page + 1 : null);
    }

    /// <summary>One gym with its sections and map; null when a stranger may not see it.</summary>
    public async Task<PublicGymDetail?> GymAsync(Guid gymId, CancellationToken ct = default)
    {
        if (contexts.Closed)
        {
            return null;
        }

        await using var db = contexts.CreateDbContext();
        if (await GymOfAsync(db, gymId, ct) is not { } gym)
        {
            return null;
        }

        var sections = await OpenSections(db, gymId).OrderBy(w => w.Name).ThenBy(w => w.Id).Select(w => new { w.Id, w.Name }).ToListAsync(ct);

        var next = await NextResetsAsync(db, gymId, ct);

        // Counted by the database: a gym can have thousands, and every page of it asks.
        var counts = (await Standing(db, gymId)
            .GroupBy(b => new { b.WallId, b.HoldColor })
            .Select(g => new { g.Key.WallId, g.Key.HoldColor, Count = g.Count(), LastSet = g.Max(b => b.SetOn) })
            .ToListAsync(ct)).ToLookup(c => c.WallId);
        var cards = sections.ConvertAll(s => new GymSectionCard(
            s.Id,
            s.Name,
            counts[s.Id].Sum(c => c.Count),
            counts[s.Id].Max(c => c.LastSet),
            SectionColors.Keys.Where(key => counts[s.Id].Any(c => c.HoldColor == key)).ToList(),
            Next(next, s.Id)));
        return new PublicGymDetail(gym, cards, await MapAsync(db, gymId, sections.ToDictionary(s => s.Id, s => s.Name), ct));
    }

    /// <summary>The most boulders of one gym that its map draws as dots.</summary>
    public const int MaxOnMap = 2000;

    /// <summary>The standing boulders of a gym's open sections, for the dots of its map, as dots; empty when a stranger may not see it.</summary>
    public async Task<IReadOnlyList<PublicMapBoulder>> MapBouldersAsync(Guid gymId, CancellationToken ct = default)
    {
        if (contexts.Closed)
        {
            return [];
        }

        await using var db = contexts.CreateDbContext();
        if (await GymOfAsync(db, gymId, ct) is null)
        {
            return [];
        }

        var found = await ReadAsync(db, gymId, Standing(db, gymId).Where(b => b.PlanX != null && b.PlanY != null), ct, MaxOnMap);
        return [.. found.Where(b => b.Boulder.Place is not null).Select(b => new PublicMapBoulder(
            b.Boulder.Id, b.SectionId, b.Boulder.Name, b.Boulder.Grade, b.Boulder.HoldColor, b.Boulder.SetOn, b.Boulder.Place!, b.Boulder.Level))];
    }

    /// <summary>An open section of that gym and its standing boulders; null when a stranger may not see it.</summary>
    public async Task<PublicSection?> SectionAsync(Guid gymId, Guid sectionId, CancellationToken ct = default)
    {
        if (contexts.Closed)
        {
            return null;
        }

        await using var db = contexts.CreateDbContext();
        if (await GymOfAsync(db, gymId, ct) is null
            || await OpenSections(db, gymId).Where(w => w.Id == sectionId).Select(w => w.Name).FirstOrDefaultAsync(ct) is not { } name)
        {
            return null;
        }

        var boulders = await ReadAsync(db, gymId, Standing(db, gymId).Where(b => b.WallId == sectionId), ct);
        return new PublicSection(sectionId, gymId, name, boulders.ConvertAll(b => b.Boulder), Next(await NextResetsAsync(db, gymId, ct), sectionId));
    }

    /// <summary>A standing boulder of that gym; null when a stranger may not see it.</summary>
    public async Task<PublicGymBoulder?> BoulderAsync(Guid gymId, Guid boulderId, CancellationToken ct = default)
    {
        if (contexts.Closed)
        {
            return null;
        }

        await using var db = contexts.CreateDbContext();
        if (await GymOfAsync(db, gymId, ct) is null)
        {
            return null;
        }

        var found = await ReadAsync(db, gymId, Standing(db, gymId).Where(b => b.Id == boulderId), ct);
        return found is [var one]
            ? new PublicGymBoulder(gymId, one.SectionId, one.SectionName, one.Boulder, Next(await NextResetsAsync(db, gymId, ct), one.SectionId))
            : null;
    }

    private static async Task<Dictionary<Guid, DateOnly>> NextResetsAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct) =>
        PublicSettingPlan.ShownToVisitors ? await PublicSettingPlan.DaysAsync(db, gymId, ct) : [];

    private static DateOnly? Next(Dictionary<Guid, DateOnly> days, Guid sectionId) => days.TryGetValue(sectionId, out var day) ? day : null;

    // With the query filters on: a public-only context reads no hidden gym.
    private static Task<PublicGym?> GymOfAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct) =>
        db.Gyms.Where(g => g.Id == gymId && !g.IsHidden).Select(g => new PublicGym(g.Id, g.Name, g.Address)).FirstOrDefaultAsync(ct);
}
