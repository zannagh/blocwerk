// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Core.Services.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>Decides the interactive public audience and projects only the fields its components can use.</summary>
public sealed class PublicGuestReader(
    PublicOnlyDbContextFactory reads, RootDbContextFactory root, ICurrentUserService current, IKioskContext kiosk, IGuestReadBudget? budget = null)
{
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(1);

    // One projection per circuit: stepping between boulders reuses it while the wall's stamp stands.
    private (string Stamp, long At, PublicGuestPage Page, string? Json)? held;

    // The signed-in guest of the last decision: their blocks decide which sharing members they are shown.
    private Guid? viewer;

    /// <summary>Gets a value indicating whether the last guest decision found somebody signed in.</summary>
    public bool SignedIn { get; private set; }

    /// <summary>Gets a value indicating whether the last read was refused because the address's budget is used up.</summary>
    public bool Limited { get; private set; }

    /// <summary>Runs <paramref name="check"/> again once before an error counts as an answer.</summary>
    public static async Task<string?> RetryOnceAsync(Func<Task<string?>> check, TimeSpan? wait = null)
    {
        try
        {
            return await check();
        }
        catch (Exception)
        {
            await Task.Delay(wait ?? TimeSpan.FromSeconds(1));
        }

        try
        {
            return await check();
        }
        catch (Exception)
        {
            return null;
        }
    }

    public async Task<bool> IsGuestAsync(Guid wallId, string? shareToken)
    {
        if (reads.Closed || !string.IsNullOrEmpty(shareToken))
        {
            return false;
        }

        await kiosk.InitializeAsync();
        if (kiosk.IsKiosk || kiosk.VisitorExpiresAt is not null || !await StillPublicAsync(wallId))
        {
            return false;
        }

        viewer = await ViewerAsync();
        SignedIn = viewer is not null;
        if (viewer is null)
        {
            return true;
        }

        // Every membership counts, including the read-only Guest role, and so does a role in the wall's gym: its
        // admins and moderators run the wall without a member row and never get the guest view of it.
        await using var db = root.CreateDbContext();
        return !await db.Walls.AnyAsync(w => w.Id == wallId && (w.OwnerId == viewer || w.Members.Any(m => m.UserId == viewer)))
            && await GymWallAccess.RoleAsync(db, wallId, viewer.Value) is null;
    }

    public async Task<bool> StillPublicAsync(Guid wallId)
    {
        await using var db = reads.CreateDbContext();
        return (await PublicWalls.GrantAsync(db, wallId)).Kind == WallReadGrantKind.Public;
    }

    /// <summary>What a watching page compares: it changes when a boulder comes or goes or a byline changes. Null when the wall is not public.</summary>
    public async Task<string?> StampAsync(Guid wallId, CancellationToken ct = default) =>
        await StillPublicAsync(wallId) ? await StampAsync(await CreditsAsync(wallId, ct), wallId, ct) : null;

    public async Task<PublicGuestPage?> ReadAsync(Guid wallId, Guid? boulderId = null, CancellationToken ct = default)
    {
        await using var db = reads.CreateDbContext();
        if (!(await PublicWalls.GrantAsync(db, wallId, ct)).IsGranted)
        {
            held = null;
            return null;
        }

        var credits = await CreditsAsync(wallId, ct);
        var stamp = await StampAsync(credits, wallId, ct);
        if (held is not { } kept || kept.Page.Wall.Id != wallId || kept.Stamp != stamp || Environment.TickCount64 - kept.At > Keep.TotalMilliseconds)
        {
            held = null;
            if (!Take() || await BuildAsync(db, wallId, credits, ct) is not { } built)
            {
                return null;
            }

            held = kept = (stamp, Environment.TickCount64, built.Page, built.Json);
        }

        return kept.Page with { Model = Schematic(kept.Page.Wall, kept.Json, boulderId, kept.Page.Links), Stamp = kept.Stamp };
    }

    /// <summary>What sharing members left on a boulder. Empty when the wall is not public; null when the budget is used up (one read per boulder).</summary>
    public async Task<PublicGuestBoulder?> BoulderAsync(Guid wallId, Guid boulderId, CancellationToken ct = default)
    {
        if (!await StillPublicAsync(wallId))
        {
            return PublicGuestBoulder.None;
        }

        if (!Take())
        {
            return null;
        }

        await using var people = root.CreateDbContext();
        return await PublicGuestBoulder.LoadAsync(people, wallId, boulderId, viewer, ct);
    }

    private async Task<(PublicGuestPage Page, string? Json)?> BuildAsync(BlocwerkDbContext db, Guid wallId, PublicSetterCredits credits, CancellationToken ct)
    {
        var rowData = await db.Walls.AsNoTracking().Where(w => w.Id == wallId).Select(w => new
        {
            w.Id, w.Name, w.Description, w.Angle, w.CurrentGeneration, w.BorderPoints,
            PhotoContentType = w.Photo != null ? w.PhotoContentType ?? "image/jpeg" : null, w.PhotoSha256,
        }).SingleOrDefaultAsync(ct);
        if (rowData is null)
        {
            return null;
        }

        var wall = new Wall
        {
            Id = rowData.Id, Name = rowData.Name, Description = rowData.Description, Angle = rowData.Angle,
            CurrentGeneration = rowData.CurrentGeneration, BorderPoints = rowData.BorderPoints, PhotoContentType = rowData.PhotoContentType,
        };
        var live = await LiveWallHolds.LoadPanelIdsAsync(db, wallId, ct);
        var panels = await db.WallPanels.AsNoTracking().Where(p => p.WallId == wallId && live.Contains(p.Id))
            .OrderBy(p => p.Row).ThenBy(p => p.Col)
            .Select(p => new WallPanelInfo(p.Id, p.Col, p.Row, true, false, p.Generation, false, 0, ContentHash.ToHex(p.PhotoSha256)))
            .ToListAsync(ct);
        wall.Segments = await db.WallSegments.AsNoTracking().Where(s => s.WallId == wallId)
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Id).ToListAsync(ct);
        wall.Holds = await LiveWallHolds.Query(db, wallId, wall.CurrentGeneration, live).AsNoTracking()
            .Select(h => new Hold
            {
                Id = h.Id, WallId = h.WallId, WallPanelId = h.WallPanelId, Generation = h.Generation,
                X = h.X, Y = h.Y, Radius = h.Radius, Color = h.Color, Category = h.Category, HandType = h.HandType,
                IsOnKickboard = h.IsOnKickboard, IsVirtual = h.IsVirtual, KeptUnconfirmedGeneration = h.KeptUnconfirmedGeneration,
                StackedOnHoldId = h.StackedOnHoldId, ShapePoints = h.ShapePoints, ShapeControlPoints = h.ShapeControlPoints,
                ShapeHoles = h.ShapeHoles, PullDx = h.PullDx, PullDy = h.PullDy, SqueezeDx = h.SqueezeDx, SqueezeDy = h.SqueezeDy,
                HoldProductId = h.HoldProductId, WidthMm = h.WidthMm, HeightMm = h.HeightMm, FacetId = h.FacetId,
                PlaneAMm = h.PlaneAMm, PlaneBMm = h.PlaneBMm, FootprintMm = h.FootprintMm, ProtrusionMm = h.ProtrusionMm,
            }).ToListAsync(ct);
        var holds = wall.Holds.ToDictionary(h => h.Id);
        var links = await db.HoldLinks.AsNoTracking().Where(l => l.WallId == wallId && l.Kind == HoldLinkKind.Same)
            .Select(l => new HoldLinkPair(l.HoldAId, l.HoldBId)).ToListAsync(ct);
        links.RemoveAll(l => !holds.ContainsKey(l.HoldAId) || !holds.ContainsKey(l.HoldBId));
        wall.Boulders = await db.Boulders.AsNoTracking().Where(b => b.WallId == wallId && !b.IsDraft && !b.IsArchived)
            .Select(b => new Boulder
            {
                Id = b.Id, Name = b.Name, Grade = b.Grade, LapGrades = b.LapGrades, WallId = b.WallId, Generation = b.Generation, IsHistoric = b.IsHistoric,
                CreatedAt = b.CreatedAt, PublishedAt = b.PublishedAt, NoMatch = b.NoMatch, KickboardFootholdsOn = b.KickboardFootholdsOn,
                HandsFollowFeet = b.HandsFollowFeet, FootColorOnly = b.FootColorOnly, CustomRule = b.CustomRule,
                Styles = b.Styles, HoldTypes = b.HoldTypes, ParentBoulderId = b.ParentBoulderId,
            }).ToListAsync(ct);
        var ids = wall.Boulders.Select(b => b.Id).ToHashSet();
        var rows = (await db.BoulderHolds.AsNoTracking().Where(h => ids.Contains(h.BoulderId)).ToListAsync(ct))
            .Where(h => holds.ContainsKey(h.HoldId)).ToLookup(h => h.BoulderId);
        foreach (var b in wall.Boulders)
        {
            b.Wall = wall;
            b.ParentBoulderId = b.ParentBoulderId is { } parent && ids.Contains(parent) ? parent : null;
            b.BoulderHolds = rows[b.Id].ToList();
            foreach (var row in b.BoulderHolds)
            {
                row.Hold = holds[row.HoldId];
            }
        }

        var styles = await WallStyleQueries.CatalogAsync(db, wallId, ct);
        var types = await WallHoldTypeQueries.CatalogAsync(db, wallId, ct);
        var json = await db.WallGeometryModels.AsNoTracking().Where(m => m.WallId == wallId && m.IsActive)
            .Select(m => m.Json).FirstOrDefaultAsync(ct);
        await using var people = root.CreateDbContext();
        var products = await ProductsAsync(people, wall.Holds, ct);
        var page = new PublicGuestPage(
            wall, ContentHash.ToHex(rowData.PhotoSha256), panels, links, styles, types, products, ids.ToDictionary(id => id, credits.Of), Schematic(wall, json, null, links))
        {
            People = await PublicGuestPeople.LoadAsync(people, wallId, viewer, ct),
        };
        return (await PublicWalls.GrantAsync(db, wallId, ct)).IsGranted ? (page, json) : null;
    }

    public async Task<WallHoldInventoryRead?> InventoryAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = reads.CreateDbContext();
        if (!Take() || !(await PublicWalls.GrantAsync(db, wallId, ct)).IsGranted
            || await PublicDocumentBuilder.WallAsync(db, wallId, ct) is not { } wall
            || await PublicDocumentBuilder.HoldsAsync(db, wallId, ct) is not { } document)
        {
            return null;
        }

        var ids = document.Holds.Select(h => h.Id).ToList();
        var holds = await db.Holds.AsNoTracking().Where(h => h.WallId == wallId && ids.Contains(h.Id))
            .Select(h => new Hold { Id = h.Id, HoldProductId = h.HoldProductId }).ToListAsync(ct);
        await using var catalogue = root.CreateDbContext();
        var products = await ProductsAsync(catalogue, holds, ct);
        var byId = holds.ToDictionary(h => h.Id, h => h.HoldProductId);
        var items = document.Holds.Select(h => h with { Product = byId.GetValueOrDefault(h.Id) }).ToList();
        return (await PublicWalls.GrantAsync(db, wallId, ct)).IsGranted
            ? new WallHoldInventoryRead(WallHoldInventoryStatus.Shown, wall.Name, false, document with { Holds = items, Products = products }, wall.Panels)
            : null;
    }

    // Only products named by granted live holds, using the public catalogue projection. Never enumerate the catalogue.
    private static async Task<List<HoldsDocumentProduct>> ProductsAsync(BlocwerkDbContext catalogue, ICollection<Hold> holds, CancellationToken ct)
    {
        var live = await HoldProductQueries.ResolveManyAsync(catalogue, holds.Select(h => h.HoldProductId).OfType<Guid>(), ct);
        foreach (var h in holds)
        {
            h.HoldProductId = h.HoldProductId is { } id && live.TryGetValue(id, out var product) ? product : null;
        }

        return await HoldsDocumentProducts.ForAsync(catalogue, holds.Select(h => h.HoldProductId), ct) ?? [];
    }

    // The bylines and the members who share: a page reloads when somebody starts or stops sharing.
    private async Task<string> StampAsync(PublicSetterCredits credits, Guid wallId, CancellationToken ct)
    {
        await using var people = root.CreateDbContext();
        var lines = credits.Bylines.OrderBy(b => b.Key).Select(b => $"{b.Key:N}{b.Value}").Concat(await PublicGuestPeople.NamesAsync(people, wallId, viewer, ct));
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join('\n', lines))));
    }

    private bool Take() => !(Limited = budget?.TryTake() == false);

    private async Task<PublicSetterCredits> CreditsAsync(Guid wallId, CancellationToken ct)
    {
        await using var people = root.CreateDbContext();
        return await PublicSetterCredits.LoadAsync(people, wallId, ct);
    }

    private async Task<Guid?> ViewerAsync()
    {
        try
        {
            return (await current.GetCurrentUserAsync()).Id;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The schematic needs only geometry. The photo viewer reads live scan imagery separately.
    private static Wall3DViewResult Schematic(Wall wall, string? json, Guid? boulder, List<HoldLinkPair> links)
    {
        if (json is null)
        {
            return new(Wall3DViewStatus.NoGeometry, wall.Name);
        }

        try
        {
            var model = WallGeometryDocument.Parse(json);
            if (model.Version == 1)
            {
                return new(Wall3DViewStatus.Ok, wall.Name, Wall3DViewBuilder.Build(wall, model, boulder, holdLinks: links));
            }
        }
        catch (JsonException)
        {
            // Same unavailable state as an unsupported model version.
        }

        return new(Wall3DViewStatus.InvalidGeometry, wall.Name);
    }
}
