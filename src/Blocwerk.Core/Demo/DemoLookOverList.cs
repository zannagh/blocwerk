// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The look-over list: every free text a copy of the source wall takes over (the wall's, segments', styles', hold types'
/// and published boulders' names) and every live panel's photo (with the panel's earlier photo), read
/// from the source as the next refresh copies it, each with the choice stored for it.
/// </summary>
internal static class DemoLookOverList
{
    /// <summary>The list for the demo <paramref name="demoId"/> of <paramref name="source"/>.</summary>
    /// <param name="db">A context.</param>
    /// <param name="source">The demo's source wall.</param>
    /// <param name="demoId">The demo wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The names, then the photos.</returns>
    public static async Task<List<DemoLookOverItem>> BuildAsync(BlocwerkDbContext db, Wall source, Guid demoId, CancellationToken ct)
    {
        var choices = (await db.DemoLookOverChoices.AsNoTracking().Where(c => c.DemoWallId == demoId).ToListAsync(ct))
            .ToDictionary(c => (c.Kind, c.Original));
        var items = new List<DemoLookOverItem>();
        foreach (var (kind, name) in await NamesAsync(db, source, ct))
        {
            items.Add(new DemoLookOverItem(kind, name, choices.GetValueOrDefault((kind, name))?.Replacement, DemoPhotoChoice.Keep, null, null));
        }

        // Asked no more, but an earlier answer that withholds it still keeps the 3D pictures out: listed until it is Keep.
        if (ContentHash.ToHex(source.PhotoSha256) is { } wallSha
            && choices.GetValueOrDefault((DemoLookOverKind.WallPhoto, wallSha)) is { Photo: not DemoPhotoChoice.Keep })
        {
            items.Add(Photo(DemoLookOverKind.WallPhoto, wallSha, "Wall photo (3D view)", null, choices));
        }

        var live = await LiveWallHolds.LoadPanelIdsAsync(db, source.Id, ct);
        var panels = await db.WallPanels.AsNoTracking()
            .Where(p => p.WallId == source.Id && p.Photo != null && p.PhotoSha256 != null)
            .Select(p => new { p.Id, p.Col, p.Row, p.Generation, Sha = p.PhotoSha256 })
            .ToListAsync(ct);
        var demoPanels = await db.WallPanels.AsNoTracking().Where(p => p.WallId == demoId)
            .Select(p => new { p.Id, p.Col, p.Row }).ToListAsync(ct);
        foreach (var p in panels.Where(p => live.Contains(p.Id)).OrderBy(p => p.Row).ThenBy(p => p.Col))
        {
            var place = string.Create(CultureInfo.InvariantCulture, $"Panel {p.Col + 1}, {p.Row + 1}");
            var demoPanel = demoPanels.FirstOrDefault(d => d.Col == p.Col && d.Row == p.Row)?.Id;

            // The earlier photo chosen before, else the cell's newest older one: listed so the admin sees what it shows.
            var sha = ContentHash.ToHex(p.Sha)!;
            var earlier = choices.GetValueOrDefault((DemoLookOverKind.PanelPhoto, sha)) is { Photo: DemoPhotoChoice.EarlierPhoto, Replacement: { } chosen }
                ? chosen
                : panels
                    .Where(e => e.Id != p.Id && e.Col == p.Col && e.Row == p.Row && e.Generation <= p.Generation)
                    .OrderByDescending(e => e.Generation).ThenBy(e => e.Id)
                    .Select(e => ContentHash.ToHex(e.Sha)).FirstOrDefault();
            items.Add(Photo(DemoLookOverKind.PanelPhoto, sha, place, demoPanel, choices) with { EarlierSha = earlier });
        }

        return items;
    }

    private static DemoLookOverItem Photo(
        DemoLookOverKind kind, string sha, string place, Guid? demoPanel, Dictionary<(DemoLookOverKind, string), DemoLookOverChoice> choices) =>
        choices.GetValueOrDefault((kind, sha)) is { } choice
            ? new(kind, sha, null, choice.Photo, place, demoPanel)
            : new(kind, sha, null, DemoPhotoChoice.LeaveOut, place, demoPanel, New: true);

    private static async Task<List<(DemoLookOverKind Kind, string Name)>> NamesAsync(BlocwerkDbContext db, Wall source, CancellationToken ct)
    {
        var names = new List<(DemoLookOverKind, string)> { (DemoLookOverKind.WallName, source.Name) };
        names.AddRange((await db.WallSegments.AsNoTracking().Where(s => s.WallId == source.Id).Select(s => s.Name).ToListAsync(ct))
            .Distinct().Order(StringComparer.CurrentCulture).Select(n => (DemoLookOverKind.SegmentName, n)));
        names.AddRange((await db.WallStyles.AsNoTracking().Where(s => s.WallId == source.Id).Select(s => s.Name).ToListAsync(ct))
            .Order(StringComparer.CurrentCulture).Select(n => (DemoLookOverKind.StyleName, n)));
        names.AddRange((await db.WallHoldTypes.AsNoTracking().Where(t => t.WallId == source.Id).Select(t => t.Name).ToListAsync(ct))
            .Order(StringComparer.CurrentCulture).Select(n => (DemoLookOverKind.HoldTypeName, n)));
        names.AddRange((await db.Boulders.AsNoTracking()
                .Where(b => b.WallId == source.Id && !b.IsDraft && !b.IsArchived && !b.IsHistoric)
                .Select(b => b.Name).ToListAsync(ct))
            .Distinct().Order(StringComparer.CurrentCulture).Select(n => (DemoLookOverKind.BoulderName, n)));
        return names;
    }
}
