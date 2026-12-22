// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// Who a visitor of a public wall reads as a boulder's setter: the setters who allow sharing their info
/// (<see cref="PublicSharingConsent"/>) and are still members of the wall, by name, and "a setter" for everyone else. A boulder with no recorded setter is
/// credited to whoever added it, under the same rule. People are read on an ordinary context, on purpose and here only: a
/// public-only context has no people at all. No user id leaves this type except beside the document, for its freshness.
/// </summary>
/// <param name="Bylines">Per boulder, the byline a visitor reads.</param>
/// <param name="People">Per boulder, the people the byline stands for, named or not.</param>
/// <param name="Sharing">The people who are named because they agreed.</param>
public sealed record PublicSetterCredits(
    IReadOnlyDictionary<Guid, string> Bylines, IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> People, IReadOnlySet<Guid> Sharing)
{
    /// <summary>Gets the boulders a report is open about: no visitor is shown them until it is decided.</summary>
    public IReadOnlySet<Guid> Reported { get; init; } = new HashSet<Guid>();

    /// <summary>Gets the credits of a wall nobody is credited on.</summary>
    public static PublicSetterCredits None { get; } =
        new(new Dictionary<Guid, string>(), new Dictionary<Guid, IReadOnlyList<Guid>>(), new HashSet<Guid>());

    /// <summary>The byline of <paramref name="boulderId"/>, "a setter" when nobody credited there agreed to be named.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <returns>The byline.</returns>
    public string Of(Guid boulderId) => Bylines.GetValueOrDefault(boulderId) ?? DocumentAudiences.PublicByline;

    /// <summary>The credits of the wall's published, unarchived boulders.</summary>
    /// <param name="db">An ordinary context (not a public-only one).</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The credits.</returns>
    public static async Task<PublicSetterCredits> LoadAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var boulders = await db.Boulders.AsNoTracking()
            .Where(b => b.WallId == wallId && !b.IsDraft && !b.IsArchived)
            .Select(b => new { b.Id, b.CreatedByUserId })
            .ToListAsync(ct);
        var ids = boulders.Select(b => b.Id).ToList();
        var setters = (await db.BoulderSetters.AsNoTracking()
                .Where(s => ids.Contains(s.BoulderId))
                .OrderBy(s => s.CreatedAt)
                .Select(s => new { s.BoulderId, s.UserId })
                .ToListAsync(ct))
            .ToLookup(s => s.BoulderId, s => s.UserId);
        var people = boulders.ToDictionary(
            b => b.Id,
            b => (IReadOnlyList<Guid>)(setters[b.Id].Any() ? setters[b.Id].Distinct().ToList() : [b.CreatedByUserId]));
        var names = await SharingNamesAsync(db, wallId, people.Values.SelectMany(p => p).Distinct().ToList(), ct);
        var bylines = people.ToDictionary(p => p.Key, p => Byline(p.Value, names));
        return new PublicSetterCredits(bylines, people, names.Keys.ToHashSet()) { Reported = await GuestReports.BouldersAsync(db, wallId, ct) };
    }

    /// <summary>The people among <paramref name="people"/> who are named to visitors right now.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="wallId">The wall; only its current members are named.</param>
    /// <param name="people">The people to ask about.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Those who allow sharing.</returns>
    public static async Task<IReadOnlySet<Guid>> SharingAsync(
        BlocwerkDbContext db, Guid wallId, IReadOnlyCollection<Guid> people, CancellationToken ct) =>
        (await SharingNamesAsync(db, wallId, people, ct)).Keys.ToHashSet();

    // Only a current member of the wall is named: a setter who left reads "a setter", whatever their switch says.
    private static async Task<Dictionary<Guid, string>> SharingNamesAsync(
        BlocwerkDbContext db, Guid wallId, IReadOnlyCollection<Guid> people, CancellationToken ct)
    {
        var ids = people.ToArray();
        var members = db.WallMembers.AsNoTracking().Where(m => m.WallId == wallId).Select(m => m.UserId);
        var rows = await PublicSharingConsent.Sharing(db, db.Users.AsNoTracking().Where(u => ids.Contains(u.Id) && members.Contains(u.Id)))
            .Select(u => new { u.Id, u.DisplayName, u.CustomDisplayName })
            .ToListAsync(ct);
        return rows
            .Select(u => new { u.Id, Name = string.IsNullOrWhiteSpace(u.CustomDisplayName) ? u.DisplayName : u.CustomDisplayName })
            .Where(u => !string.IsNullOrWhiteSpace(u.Name))
            .ToDictionary(u => u.Id, u => u.Name!);
    }

    // The named setters, then one "a setter" for all the others together: how many stay unnamed is not told.
    private static string Byline(IReadOnlyList<Guid> people, Dictionary<Guid, string> names)
    {
        var named = people.Where(names.ContainsKey).Select(p => names[p]).ToList();
        if (named.Count < people.Count)
        {
            named.Add(DocumentAudiences.PublicByline);
        }

        return BoulderSetterNames.Format(named);
    }
}
