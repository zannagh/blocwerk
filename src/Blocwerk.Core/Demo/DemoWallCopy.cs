// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Demo;

/// <summary>
/// Makes a new demo wall from a source wall: an anonymised copy anybody can read through its share token. Only what
/// <see cref="DemoWallCopyPlan"/> lists as copied goes over: the wall's settings, its live panels, holds and links, its
/// published boulders and their ticks and ratings, with every person replaced by a made-up climber, every copied time
/// cut to a shifted day (<see cref="DemoDates"/>) and every photo cleaned of metadata. The demo has an
/// owner nobody signs in as, no member, no invite and no key, so nobody but the app admin's refresh writes to it.
/// </summary>
/// <remarks>
/// It reads and writes outside any session (<see cref="RootDbContextFactory"/>), so hidden accounts' ticks and ratings
/// are left out as for any viewer, and it saves in one go: the demo is there whole or not at all.
/// </remarks>
internal sealed class DemoWallCopy(RootDbContextFactory contexts, ILogger<DemoWallCopy> logger)
{
    /// <summary>Copies <paramref name="sourceWallId"/> into a new demo wall.</summary>
    /// <param name="sourceWallId">The wall to copy, such as The Attic.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What was made.</returns>
    public async Task<DemoCopyResult> CreateAsync(Guid sourceWallId, CancellationToken ct)
    {
        await using var db = contexts.CreateDbContext();
        var source = await db.Walls.AsNoTracking().FirstOrDefaultAsync(w => w.Id == sourceWallId, ct)
                     ?? throw new InvalidOperationException("The source wall does not exist.");
        if (source.IsDemo)
        {
            throw new InvalidOperationException("A demo wall is not copied into another demo.");
        }

        var owner = DemoUsers.Create(DemoUsers.OwnerName);
        db.Users.Add(owner);
        var wall = DemoWallShell.Build(source, owner.Id);
        db.Walls.Add(wall);
        await DemoWallShell.AddSettingsAsync(db, source.Id, wall.Id, ct);

        var people = new DemoPseudonyms(await RealNamesAsync(db, source.Id, ct), db.IsListedAsHidden);
        var dates = new DemoDates();
        var holds = await DemoHoldCopy.AddAsync(db, source, wall.Id, dates, ct);
        var boulders = await DemoBoulderCopy.AddAsync(db, source.Id, wall.Id, holds, people, dates, ct);
        await DemoStatsCopy.AddAsync(db, boulders, people, dates, ct);
        db.Users.AddRange(people.Created);
        await db.SaveChangesAsync(ct);

        var result = new DemoCopyResult(wall.Id, wall.ShareToken!, holds.Count, boulders.Count, people.Created.Count);
        logger.LogInformation(
            "Demo wall {DemoWallId} made from {SourceWallId}: {Holds} holds, {Boulders} boulders, {People} pseudonyms",
            result.WallId, source.Id, result.Holds, result.Boulders, result.Pseudonyms);
        return result;
    }

    /// <summary>The names of everybody on the source wall: members, setters, climbers and raters, as shown and as signed up.</summary>
    private static async Task<List<string>> RealNamesAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var names = await db.Users.AsNoTracking()
            .Where(u => db.WallMembers.Any(m => m.WallId == wallId && m.UserId == u.Id)
                        || db.Boulders.Any(b => b.WallId == wallId && b.CreatedByUserId == u.Id)
                        || db.Attempts.Any(a => a.UserId == u.Id && a.Boulder.WallId == wallId)
                        || db.BoulderRatings.Any(r => r.UserId == u.Id && r.Boulder.WallId == wallId)
                        || db.BoulderSetters.Any(s => s.UserId == u.Id && s.Boulder.WallId == wallId))
            .Select(u => new { u.DisplayName, u.CustomDisplayName })
            .ToListAsync(ct);
        return [.. names.SelectMany(n => new[] { n.DisplayName, n.CustomDisplayName ?? string.Empty })];
    }
}
