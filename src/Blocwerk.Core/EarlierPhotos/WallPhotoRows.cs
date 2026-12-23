// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>Every committed photo of a wall by its hash, without its bytes, and which of them the wall shows today.</summary>
internal sealed class WallPhotoRows
{
    private WallPhotoRows(string? wallSha, List<PanelRow> panels, List<ResetRow> resets)
    {
        (WallSha, Panels, Resets) = (wallSha, panels, resets);

        // The same rule as LiveWallHolds: the newest panel with a photo at its place, the smallest id on a tie.
        var live = panels.GroupBy(p => (p.Col, p.Row))
            .Select(g => g.OrderByDescending(p => p.Generation).ThenBy(p => p.Id).First()).ToList();
        LiveIds = live.Select(p => p.Id).ToHashSet();
        Todays = live.SelectMany(p => new[] { p.Sha, p.OriginalSha }).OfType<string>().ToHashSet(StringComparer.Ordinal);

        // The wall row's own photo counts only while no middle panel stands for it (see CoverPhotoShas).
        if (wallSha is not null && !live.Exists(p => p is { Col: 0, Row: 0 }))
        {
            Todays.Add(wallSha);
        }
    }

    public string? WallSha { get; }

    public List<PanelRow> Panels { get; }

    public List<ResetRow> Resets { get; }

    public HashSet<Guid> LiveIds { get; }

    /// <summary>Gets the hashes of the photos shown today, and of the originals behind their crops.</summary>
    public HashSet<string> Todays { get; }

    /// <summary>Every hash a row holds, without the ones that go: the photos that stay whole, today's and the other earlier ones.</summary>
    public HashSet<string> Staying(IReadOnlySet<string> going) =>
        Panels.SelectMany(p => new[] { p.Sha, p.OriginalSha }).Concat(Resets.Select(r => r.Sha)).Append(WallSha)
            .OfType<string>().Where(s => !going.Contains(s)).ToHashSet(StringComparer.Ordinal);

    public static async Task<WallPhotoRows> LoadAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var wall = await db.Walls.IgnoreQueryFilters().AsNoTracking().Where(w => w.Id == wallId)
            .Select(w => new { Has = w.Photo != null, w.PhotoSha256 }).FirstAsync(ct);
        var panels = await db.WallPanels.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.WallId == wallId && p.Photo != null)
            .Select(p => new
            {
                p.Id, p.Col, p.Row, p.Generation, p.PhotoSha256, p.CreatedAt, p.PhotoRemovedAt,
                Crop = db.WallPanelCrops.Where(c => c.WallPanelId == p.Id).Select(c => new { c.OriginalPhotoSha256 }).FirstOrDefault(),
            })
            .ToListAsync(ct);
        var resets = await db.WallResets.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.WallId == wallId && r.PreviousPhoto != null)
            .Select(r => new { r.Id, r.Generation, r.PreviousPhotoSha256, r.ResetAt, r.PhotoRemovedAt })
            .ToListAsync(ct);
        if ((wall.Has && wall.PhotoSha256 is null) || resets.Exists(r => r.PreviousPhotoSha256 is null)
            || panels.Exists(p => p.PhotoSha256 is null || p.Crop is { OriginalPhotoSha256: null }))
        {
            // The copies are found by their hash; photos from before the hashes get theirs shortly after a start.
            throw new UserFacingException("The server is still preparing this wall's photos. Please try again in a few minutes.");
        }

        return new WallPhotoRows(
            ContentHash.ToHex(wall.PhotoSha256),
            panels.ConvertAll(p => new PanelRow(
                p.Id, p.Col, p.Row, p.Generation, ContentHash.ToHex(p.PhotoSha256)!, ContentHash.ToHex(p.Crop?.OriginalPhotoSha256), p.CreatedAt, p.PhotoRemovedAt)),
            resets.ConvertAll(r => new ResetRow(r.Id, r.Generation, ContentHash.ToHex(r.PreviousPhotoSha256)!, r.ResetAt, r.PhotoRemovedAt)));
    }

    /// <summary>The hash and those of every cut of the same picture: a crop and its original belong together.</summary>
    public HashSet<string> SamePicture(string sha)
    {
        var found = new HashSet<string>(StringComparer.Ordinal) { sha };
        int before;
        do
        {
            before = found.Count;
            foreach (var panel in Panels.Where(p => p.OriginalSha is not null && (found.Contains(p.Sha) || found.Contains(p.OriginalSha))))
            {
                found.Add(panel.Sha);
                found.Add(panel.OriginalSha!);
            }
        }
        while (found.Count > before);
        return found;
    }

    internal sealed record PanelRow(
        Guid Id, int Col, int Row, int Generation, string Sha, string? OriginalSha, DateTimeOffset At, DateTimeOffset? RemovedAt);

    internal sealed record ResetRow(Guid Id, int Generation, string Sha, DateTimeOffset At, DateTimeOffset? RemovedAt);
}
