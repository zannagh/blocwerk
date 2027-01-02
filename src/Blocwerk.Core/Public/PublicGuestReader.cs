// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Core.Services.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>Decides the interactive public audience and projects only the fields its components can use.</summary>
public sealed partial class PublicGuestReader(
    PublicOnlyDbContextFactory reads, RootDbContextFactory root, ICurrentUserService current, IKioskContext kiosk, IGuestReadBudget? budget = null,
    Wall3DViewCache? photoCache = null, GuestNameParts? nameParts = null)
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

    /// <summary>
    /// Whether this session reads the wall as a guest: it is public, and nobody is signed in or somebody who is no member.
    /// A share link makes no difference: it leads to the same page (<c>PublicWallRedirect</c>), and never to more.
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <returns>True for a guest.</returns>
    public async Task<bool> IsGuestAsync(Guid wallId)
    {
        if (reads.Closed)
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
        return viewer is null || !await IsMemberAsync(wallId, viewer.Value);
    }

    /// <summary>Whether a share link of a public wall leads this session to the public page: nobody signed in, or no member.</summary>
    /// <param name="wallId">The wall.</param>
    /// <returns>False for a member.</returns>
    public async Task<bool> IsNoMemberAsync(Guid wallId) => await ViewerAsync() is not { } id || !await IsMemberAsync(wallId, id);

    public async Task<bool> StillPublicAsync(Guid wallId)
    {
        await using var db = reads.CreateDbContext();
        return (await PublicWalls.GrantAsync(db, wallId)).Kind == WallReadGrantKind.Public;
    }

    /// <summary>What a watching page compares: it changes when a boulder comes or goes, when somebody appears differently, and when something on the page is removed or reported. Null when the wall is not public.</summary>
    public async Task<string?> StampAsync(Guid wallId, CancellationToken ct = default) =>
        await StillPublicAsync(wallId) && await StateAsync(wallId, ct) is var state ? state.Stamp(await GoneAsync(ct)) : null;

    public async Task<PublicGuestPage?> ReadAsync(Guid wallId, Guid? boulderId = null, CancellationToken ct = default)
    {
        await using var db = reads.CreateDbContext();
        if (!(await PublicWalls.GrantAsync(db, wallId, ct)).IsGranted)
        {
            held = null;
            return null;
        }

        boulderRows = new();
        var state = await StateAsync(wallId, ct);
        var stamp = state.Stamp(await GoneAsync(ct));
        if (held is not { } kept || kept.Page.Wall.Id != wallId || kept.Stamp != stamp || Environment.TickCount64 - kept.At > Keep.TotalMilliseconds)
        {
            held = null;
            if (!Take() || await BuildAsync(db, wallId, state, ct) is not { } built)
            {
                return null;
            }

            held = kept = (state.Stamp(gone: 0), Environment.TickCount64, built.Page, built.Json);
        }

        return kept.Page with { Model = Schematic(kept.Page.Wall, kept.Json, boulderId, kept.Page.Links), Stamp = kept.Stamp };
    }

    /// <summary>What went on at a boulder, by people as this visit shows them. Empty when the wall is not public; null when the budget is used up (one read per boulder).</summary>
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
        var rows = new GuestShownRows();
        var cast = VisitOf(wallId).Meet(await GuestPeopleQueries.LoadAsync(people, wallId, viewer, ct), await NameParts.OfAsync(people, wallId, ct));
        var content = await PublicGuestBoulder.LoadAsync(people, wallId, boulderId, cast, rows, ct);
        boulderRows = rows;
        return content;
    }

    private async Task<(PublicGuestPage Page, string? Json)?> BuildAsync(BlocwerkDbContext db, Guid wallId, GuestWallState state, CancellationToken ct)
    {
        var rowData = await db.Walls.AsNoTracking().Where(w => w.Id == wallId).Select(w => new
        {
            w.Id, w.Name, w.Description, w.Angle, w.CurrentGeneration, w.BorderPoints,
            PhotoContentType = w.Photo != null ? w.PhotoContentType ?? "image/jpeg" : null,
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
        var covers = await CoverPhotoShas.ReadAsync(db, db.Walls, [wallId], ct);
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
                ShapeHoles = h.ShapeHoles, SetMemberId = h.SetMemberId, Mount = h.Mount, PullDx = h.PullDx, PullDy = h.PullDy, SqueezeDx = h.SqueezeDx, SqueezeDy = h.SqueezeDy,
                TurnDeg = h.TurnDeg, TurnFrameId = h.TurnFrameId, ForHand = h.ForHand, UseWallArrow = h.UseWallArrow,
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
        await HoldBackAsync(wall, ids, ct);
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
        var products = HoldsDocumentProducts.Map(wallId, await ProductsAsync(people, wallId, wall.Holds, ct)) ?? [];
        var cast = VisitOf(wallId).Meet(state.People, await NameParts.OfAsync(people, wallId, ct));
        var shown = new GuestShownRows();
        var page = new PublicGuestPage(
            wall, covers.GetValueOrDefault(wallId), panels, links, styles, types, products, wall.Boulders.ToDictionary(b => b.Id, b => cast.Byline(state.Credits.People.GetValueOrDefault(b.Id) ?? [], cast.IsTelling(b.Name, b.CustomRule))), Schematic(wall, json, null, links))
        {
            PhotoAspects = await PhotoShapeReader.ReadAsync(db, wallId, panels.ConvertAll(p => p.Id), photoCache, ct),
            People = await PublicGuestPeople.LoadAsync(people, wallId, cast, shown, ct),
            Leaderboard = state.Leaderboard ? await BoardAsync(people, wallId, cast, ct) : null,
        };
        wallRows = shown;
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
            .Select(h => new Hold { Id = h.Id, HoldProductId = h.HoldProductId, SetMemberId = h.SetMemberId, Mount = h.Mount }).ToListAsync(ct);
        await using var catalogue = root.CreateDbContext();
        var views = await ProductsAsync(catalogue, wallId, holds, ct);
        var byId = holds.ToDictionary(h => h.Id);
        var items = document.Holds
            .Select(h => byId.GetValueOrDefault(h.Id) is { } hold
                ? HoldsDocumentProducts.Place(h with { Product = hold.HoldProductId }, hold.SetMemberId, hold.Mount, views)
                : h)
            .ToList();
        return (await PublicWalls.GrantAsync(db, wallId, ct)).IsGranted
            ? new WallHoldInventoryRead(WallHoldInventoryStatus.Shown, wall.Name, false, document with { Holds = items, Products = HoldsDocumentProducts.Map(wallId, views) }, wall.Panels)
            : null;
    }

    // Only products named by granted live holds, using the public catalogue projection. Never enumerate the catalogue.
    private static async Task<Dictionary<Guid, HoldProductView>> ProductsAsync(
        BlocwerkDbContext catalogue, Guid wallId, ICollection<Hold> holds, CancellationToken ct)
    {
        var live = await HoldProductQueries.ResolveManyAsync(catalogue, holds.Select(h => h.HoldProductId).OfType<Guid>(), ct);
        foreach (var h in holds)
        {
            h.HoldProductId = h.HoldProductId is { } id && live.TryGetValue(id, out var product) ? product : null;
        }

        return await HoldsDocumentProducts.ViewsAsync(catalogue, wallId, holds.Select(h => h.HoldProductId), ct);
    }

    // Every membership counts, including the read-only Guest role, and so does a role in the wall's gym: its admins and
    // moderators run the wall without a member row and never get the guest view of it.
    private async Task<bool> IsMemberAsync(Guid wallId, Guid userId)
    {
        await using var db = root.CreateDbContext();
        return await db.Walls.AnyAsync(w => w.Id == wallId && (w.OwnerId == userId || w.Members.Any(m => m.UserId == userId)))
            || await GymWallAccess.RoleAsync(db, wallId, userId) is not null;
    }

    private bool Take() => !(Limited = budget?.TryTake() == false);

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
}
