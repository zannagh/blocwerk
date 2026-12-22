// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>The people of the page: who they are to this visit, and what makes an open page read again.</summary>
public sealed partial class PublicGuestReader
{
    // The names this visit was given. Pages render on the server's side of one connection, so they keep them together.
    private readonly GuestVisit visit = new();

    // What is behind the open page, so that it notices when some of it goes.
    private GuestShownRows wallRows = new();
    private GuestShownRows boulderRows = new();

    // A reported boulder waits for the decision, and a guest reads on which day a boulder was made, not when.
    private async Task HoldBackAsync(Wall wall, HashSet<Guid> ids, CancellationToken ct)
    {
        await using var db = root.CreateDbContext();
        ids.ExceptWith(await GuestReports.Open(db, ReportTargetKind.Boulder).Where(id => db.Boulders.Any(b => b.Id == id && b.WallId == wall.Id)).ToListAsync(ct));
        wall.Boulders = wall.Boulders.Where(b => ids.Contains(b.Id)).OrderBy(b => b.CreatedAt).ToList();
        foreach (var b in wall.Boulders)
        {
            b.CreatedAt = Day(b.CreatedAt);
            b.PublishedAt = b.PublishedAt is { } published ? Day(published) : null;
        }

        static DateTimeOffset Day(DateTimeOffset at) => new(at.UtcDateTime.Date, TimeSpan.Zero);
    }

    private async Task<int> GoneAsync(CancellationToken ct)
    {
        await using var db = root.CreateDbContext();
        return await wallRows.GoneAsync(db, ct) + await boulderRows.GoneAsync(db, ct);
    }

    private async Task<GuestWallState> StateAsync(Guid wallId, CancellationToken ct)
    {
        await using var db = root.CreateDbContext();
        var credits = await PublicSetterCredits.LoadAsync(db, wallId, ct);
        var reported = await GuestReports.Open(db, ReportTargetKind.Boulder).Where(id => credits.People.Keys.Contains(id)).ToListAsync(ct);
        return new GuestWallState(credits, await GuestPeopleQueries.LoadAsync(db, wallId, viewer, ct), reported);
    }
}
