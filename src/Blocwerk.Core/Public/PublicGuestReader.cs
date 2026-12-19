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
    PublicOnlyDbContextFactory reads, RootDbContextFactory root, IVisitKeys visits, ICurrentUserService current, IKioskContext kiosk)
{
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

        if (await ViewerAsync() is not { } viewer)
        {
            return true;
        }

        // Every membership counts, including the read-only Guest role.
        await using var db = root.CreateDbContext();
        return !await db.Walls.AnyAsync(w => w.Id == wallId && (w.OwnerId == viewer || w.Members.Any(m => m.UserId == viewer)));
    }

    public async Task<bool> StillPublicAsync(Guid wallId)
    {
        await using var db = reads.CreateDbContext();
        return (await PublicWalls.GrantAsync(db, wallId)).Kind == WallReadGrantKind.Public;
    }

    public async Task<PublicGuestPage?> ReadAsync(Guid wallId, Guid? boulderId = null, bool withContent = false, CancellationToken ct = default)
    {
        await using var db = reads.CreateDbContext();
        if (!(await PublicWalls.GrantAsync(db, wallId, ct)).IsGranted)
        {
            return null;
        }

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
                Id = b.Id, Name = b.Name, Grade = b.Grade, WallId = b.WallId, Generation = b.Generation, IsHistoric = b.IsHistoric,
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
        var model = Schematic(wall, json, boulderId, links);
        await using var people = root.CreateDbContext();
        var credits = await PublicSetterCredits.LoadAsync(people, wallId, ct);
        var products = await ProductsAsync(people, wall.Holds, ct);
        var visit = visits.Issue(wallId);
        IReadOnlyList<PublicComment> comments = [];
        IReadOnlyList<PublicVideo> videos = [];
        if (withContent && boulderId is { } id && ids.Contains(id))
        {
            var key = visits.Open(visit, wallId) ?? throw new InvalidOperationException("Invalid visit.");
            var identities = VisitorIdentities.Assign(key, await PublicPeople.OfWallAsync(people, wallId, ct));
            var viewer = await ViewerAsync();
            comments = await PublicVisitContent.CommentsAsync(people, id, identities, viewer, ct);
            videos = await PublicVisitContent.VideosAsync(people, id, identities, viewer, ct);
        }

        return (await PublicWalls.GrantAsync(db, wallId, ct)).IsGranted
            ? new PublicGuestPage(wall, ContentHash.ToHex(rowData.PhotoSha256), panels, links, styles, types, products, ids.ToDictionary(id => id, credits.Of), visit, comments, videos, model)
            : null;
    }

    public async Task<WallHoldInventoryRead?> InventoryAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = reads.CreateDbContext();
        if (!(await PublicWalls.GrantAsync(db, wallId, ct)).IsGranted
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

    // Scan files, textures and splats are outside the public asset allow-list. The schematic needs only geometry.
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
