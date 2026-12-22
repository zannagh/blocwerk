// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <summary>
/// Fills an empty demo wall from its source: settings, live panels, holds and links, published boulders with their ticks
/// and ratings under pseudonyms, the 3D view and the scan view. The same for a new demo and for a refresh in place, so
/// both copy exactly what <see cref="DemoWallCopyPlan.Copied"/> lists.
/// </summary>
internal static class DemoWallContent
{
    /// <summary>Adds the copied content to <paramref name="wall"/>, unsaved.</summary>
    /// <param name="db">The copy's context.</param>
    /// <param name="source">The wall copied from.</param>
    /// <param name="wall">The demo wall, empty.</param>
    /// <param name="lookOver">The app admin's choices for names and photos.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What was added.</returns>
    public static async Task<DemoCopyResult> AddAsync(
        BlocwerkDbContext db, Wall source, Wall wall, DemoLookOver lookOver, CancellationToken ct)
    {
        await DemoWallShell.AddSettingsAsync(db, source.Id, wall.Id, lookOver, ct);
        var people = new DemoPseudonyms(await RealNamesAsync(db, source.Id, ct), db.IsListedAsHidden);
        var dates = await DemoDates.ForSourceAsync(db, source.Id, ct);
        var live = await DemoHoldCopy.AddAsync(db, source, wall.Id, dates, lookOver, ct);
        TakeCover(db, wall);
        var boulders = await DemoBoulderCopy.AddAsync(db, source.Id, wall.Id, live.Holds, people, dates, lookOver, ct);
        await DemoStatsCopy.AddAsync(db, boulders, people, dates, ct);

        // Textures, splats and scan imagery are made from all the photos together and not tracked per photo, so a photo
        // the admin left out or replaced takes all of them out: the 3D view shows untextured geometry only. So does a wall
        // without a live panel photo, where the admin was asked about none, and an earlier answer to leave out the wall's own photo.
        var untextured = live.PhotoWithheld || live.Panels.Count == 0 || lookOver.WithholdsWallPhoto(source.PhotoSha256);
        var model = await DemoModelCopy.AddAsync(db, source.Id, wall.Id, untextured, ct);
        await DemoScanViewCopy.AddAsync(db, source.Id, live.Panels, model, untextured, ct);
        db.Users.AddRange(people.Created);
        return new DemoCopyResult(wall.Id, wall.ShareToken, live.Holds.Count, boulders.Count, people.Created.Count);
    }

    /// <summary>The demo's own photo is the one its centre panel shows, or none.</summary>
    private static void TakeCover(BlocwerkDbContext db, Wall wall)
    {
        var centre = db.WallPanels.Local.FirstOrDefault(p => p.WallId == wall.Id && p.Col == 0 && p.Row == 0);
        (wall.Photo, wall.PhotoContentType) = (centre?.Photo, centre?.PhotoContentType);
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
