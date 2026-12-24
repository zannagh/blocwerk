// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Access;

/// <summary>
/// A public-only context reads the sets the public documents list, on public walls, and every other set not at all: the
/// walk below queries every set of the model without a predicate.
/// </summary>
public sealed class PublicOnlySetsTests
{
    [Fact]
    public async Task EverySetOfTheModel_IsEitherListedAsReadable_OrClosedByTheFilter()
    {
        using var h = new WallTestHarness();
        await using var db = h.CreateContext();

        var unfiltered = db.Model.GetEntityTypes()
            .Where(t => t.BaseType is null && !t.IsOwned() && t.ClrType != typeof(Wall))
            .Where(t => !t.GetDeclaredQueryFilters().Any(f => f.Key == BlocwerkDbContext.PublicOnlyFilter))
            .Select(t => t.ClrType.Name)
            .Order()
            .ToList();

        Assert.Empty(unfiltered);
    }

    [Fact]
    public void TheReadableSets_AreExactlyTheOnesThePublicDocumentsAreBuiltFrom()
    {
        // A change here is a decision about what a visitor may read: add a set only with its predicate and its test.
        Assert.Equal(
            new[]
            {
                nameof(Boulder), nameof(BoulderHold), nameof(Gym), nameof(Hold), nameof(HoldLink), nameof(Wall), nameof(WallGeometryModel),
                nameof(WallGeometrySplat), nameof(WallGeometryTexture), nameof(WallHoldType), nameof(WallPanel),
                nameof(WallSegment), nameof(WallStyle),
            },
            BlocwerkDbContext.PublicReadableSets.Select(t => t.Name).Order().ToArray());
    }

    [Fact]
    public async Task QueryingEverySetWithoutPredicates_GivesOnlyPublicRows_AndNoPersonAnywhere()
    {
        using var h = new WallTestHarness();
        var (privateId, publicId) = await SeedAsync(h);
        await using var db = new PublicOnlyDbContextFactory(h.RootContextFactory, Blocwerk.Core.Access.PublicWallsSwitch.On).CreateDbContext();

        foreach (var type in db.Model.GetEntityTypes().Where(t => t.BaseType is null && !t.IsOwned()).Select(t => t.ClrType))
        {
            var rows = await RowsOfAsync(db, type);
            if (!BlocwerkDbContext.PublicReadableSets.Contains(type))
            {
                Assert.True(rows.Count == 0, $"{type.Name} is closed to a public reader but gave {rows.Count} rows");
                continue;
            }

            foreach (var row in rows)
            {
                Assert.NotEqual(privateId, WallOf(row));
            }
        }

        Assert.Equal([publicId], await db.Walls.Select(w => w.Id).ToListAsync());
        Assert.Empty(await db.Users.ToListAsync());
        Assert.Empty(await db.Walls.SelectMany(w => w.Members).ToListAsync());
        Assert.Empty(await db.Walls.SelectMany(w => w.Members).Select(m => m.User).ToListAsync());
        Assert.Empty(await db.BoulderComments.ToListAsync());
        Assert.Empty(await db.BetaVideos.ToListAsync());
        Assert.Empty(await db.ActivityLog.ToListAsync());
        Assert.Empty(await db.Attempts.ToListAsync());
        Assert.Empty(await db.WallImages.ToListAsync());
        Assert.Empty(await db.WallChanges.ToListAsync());
        Assert.Empty(await db.WallVisitLinks.ToListAsync());
    }

    [Fact]
    public async Task ASectionOfAVisibleGym_GivesNoRow_InAnySetAVisitorReads()
    {
        using var h = new WallTestHarness();
        var sectionId = await SeedSectionAsync(h);
        await using var db = new PublicOnlyDbContextFactory(h.RootContextFactory, Blocwerk.Core.Access.PublicWallsSwitch.On).CreateDbContext();
        await using var all = h.CreateContext();
        var leaking = new List<string>();
        foreach (var type in BlocwerkDbContext.PublicReadableSets.Where(t => t != typeof(Gym) && t != typeof(Wall)))
        {
            Assert.True((await RowsOfAsync(all, type)).Count > 0, $"{type.Name}: the section has no row, so this shows nothing");
            if ((await RowsOfAsync(db, type)).Count > 0)
            {
                leaking.Add(type.Name);
            }
        }

        Assert.Empty(leaking);

        // The same rows on a wall of the gym are public: only the kind closes them.
        await all.Walls.IgnoreQueryFilters().Where(w => w.Id == sectionId).ExecuteUpdateAsync(s => s.SetProperty(w => w.Kind, WallKind.Board));
        foreach (var type in BlocwerkDbContext.PublicReadableSets)
        {
            Assert.True((await RowsOfAsync(db, type)).Count > 0, $"{type.Name} is closed for another reason than the kind");
        }
    }

    [Fact]
    public async Task WithTheInstanceSwitchOff_EverySet_GivesNothing_APublicWallIncluded()
    {
        using var h = new WallTestHarness();
        var (_, publicId) = await SeedAsync(h);
        await using var db = new PublicOnlyDbContextFactory(h.RootContextFactory, Blocwerk.Core.Access.PublicWallsSwitch.Off).CreateDbContext();

        foreach (var type in db.Model.GetEntityTypes().Where(t => t.BaseType is null && !t.IsOwned()).Select(t => t.ClrType))
        {
            var rows = await RowsOfAsync(db, type);
            Assert.True(rows.Count == 0, $"{type.Name} gave {rows.Count} rows with public walls switched off");
        }

        Assert.True(db.PublicClosed);
        Assert.Equal(Blocwerk.Core.Access.WallReadGrantKind.None, (await Blocwerk.Core.Access.PublicWalls.GrantAsync(db, publicId)).Kind);
    }

    [Fact]
    public async Task APublicReader_SeesPublishedUnarchivedBouldersOnly_AndTheirHolds()
    {
        using var h = new WallTestHarness();
        var (_, publicId) = await SeedAsync(h);
        await using var db = new PublicOnlyDbContextFactory(h.RootContextFactory, Blocwerk.Core.Access.PublicWallsSwitch.On).CreateDbContext();

        var names = await db.Boulders.Select(b => b.Name).Order().ToListAsync();

        Assert.Equal(["Open"], names);
        Assert.Single(await db.BoulderHolds.ToListAsync());
        Assert.Equal([publicId], await db.Boulders.Select(b => b.WallId).Distinct().ToListAsync());
    }

    [Fact]
    public async Task OnlyTheActive3DModel_AndItsFiles_AreReadable()
    {
        using var h = new WallTestHarness();
        var (_, publicId) = await SeedAsync(h);
        await using var db = new PublicOnlyDbContextFactory(h.RootContextFactory, Blocwerk.Core.Access.PublicWallsSwitch.On).CreateDbContext();

        Assert.Equal(["active"], await db.WallGeometryModels.Select(m => m.Source).ToListAsync());
        Assert.Equal(["A1"], await db.WallGeometryTextures.Select(t => t.FacetId).ToListAsync());
        Assert.Single(await db.WallGeometrySplats.ToListAsync());
        Assert.Equal([publicId], await db.WallGeometryModels.Select(m => m.WallId).ToListAsync());
    }

    [Fact]
    public async Task AnOrdinaryContext_IsNotNarrowed_ByTheFilters()
    {
        using var h = new WallTestHarness();
        await SeedAsync(h);
        await using var db = h.CreateContext();

        Assert.Equal(6, await db.Boulders.CountAsync());
        Assert.NotEmpty(await db.WallMembers.ToListAsync());
        Assert.NotEmpty(await db.Users.ToListAsync());
        Assert.Equal(4, await db.WallGeometryModels.CountAsync());
    }

    private static async Task<List<object>> RowsOfAsync(BlocwerkDbContext db, Type type)
    {
        var set = typeof(DbContext).GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!.MakeGenericMethod(type).Invoke(db, null)!;
        var asNoTracking = typeof(EntityFrameworkQueryableExtensions).GetMethod(nameof(EntityFrameworkQueryableExtensions.AsNoTracking))!
            .MakeGenericMethod(type).Invoke(null, [set])!;
        var toList = typeof(EntityFrameworkQueryableExtensions).GetMethod(nameof(EntityFrameworkQueryableExtensions.ToListAsync))!
            .MakeGenericMethod(type);
        var task = (Task)toList.Invoke(null, [asNoTracking, CancellationToken.None])!;
        await task;
        return ((System.Collections.IEnumerable)task.GetType().GetProperty("Result")!.GetValue(task)!).Cast<object>().ToList();
    }

    private static Guid? WallOf(object row) =>
        row.GetType().GetProperty("WallId", BindingFlags.Public | BindingFlags.Instance)?.GetValue(row) as Guid?
        ?? (row is Wall wall ? wall.Id : null);

    private static async Task<(Guid PrivateId, Guid PublicId)> SeedAsync(WallTestHarness h)
    {
        var holds = await h.SeedWallAsync(holdCount: 2);
        await using var db = h.CreateContext();
        var publicWall = new Wall { Name = "Open", OwnerId = h.Owner.Id, IsPublic = true };
        db.Walls.Add(publicWall);
        db.WallMembers.Add(new WallMember { WallId = publicWall.Id, UserId = h.Owner.Id, Role = WallRole.Admin });
        var publicHold = new Hold { WallId = publicWall.Id, X = 0.1, Y = 0.1, Radius = 0.02 };
        db.Holds.Add(publicHold);
        foreach (var wallId in new[] { h.WallId, publicWall.Id })
        {
            var open = new Boulder { WallId = wallId, Name = wallId == publicWall.Id ? "Open" : "Hidden", CreatedByUserId = h.Owner.Id };
            var draft = new Boulder { WallId = wallId, Name = "Draft", CreatedByUserId = h.Owner.Id, IsDraft = true };
            var archived = new Boulder { WallId = wallId, Name = "Archived", CreatedByUserId = h.Owner.Id, IsArchived = true };
            db.Boulders.AddRange(open, draft, archived);
            db.BoulderHolds.Add(new BoulderHold { BoulderId = open.Id, HoldId = wallId == publicWall.Id ? publicHold.Id : holds[0].Id, Type = HoldType.Normal });
            db.BoulderHolds.Add(new BoulderHold { BoulderId = draft.Id, HoldId = wallId == publicWall.Id ? publicHold.Id : holds[0].Id, Type = HoldType.Normal });
            db.BoulderComments.Add(new BoulderComment { BoulderId = open.Id, UserId = h.Owner.Id, Text = "secret" });
            db.Attempts.Add(new Attempt { BoulderId = open.Id, UserId = h.Owner.Id, Type = AttemptType.Send });
            db.WallImages.Add(new WallImage { WallId = wallId, StoragePath = "g.jpg", ContentType = "image/jpeg", SizeBytes = 1 });
            AddModels(db, wallId);
        }

        await db.SaveChangesAsync();
        return (h.WallId, publicWall.Id);
    }

    private static async Task<Guid> SeedSectionAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        db.Users.Add(h.Owner);
        var gym = new Gym { Name = "Blockhaus", Address = "Musterstr. 1, Freiburg", OwnerId = h.Owner.Id };
        var section = new Wall { Name = "Cave", OwnerId = h.Owner.Id, GymId = gym.Id, Kind = WallKind.Section };

        // Out of update mode, which the database refuses otherwise: so it is its kind that keeps it from visitors here.
        await db.Database.OpenConnectionAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA ignore_check_constraints = ON");
        db.AddRange(gym, section, new WallPanel { WallId = section.Id }, new WallSegment { WallId = section.Id, Name = "Left" });
        var holds = new[] { 0.1, 0.2 }.Select(x => new Hold { WallId = section.Id, X = x, Y = x, Radius = 0.02 }).ToArray();
        db.AddRange(holds);
        db.Add(new HoldLink { WallId = section.Id, HoldAId = holds[0].Id, HoldBId = holds[1].Id });
        db.AddRange(new WallStyle { WallId = section.Id, Name = "Crack" }, new WallHoldType { WallId = section.Id, Name = "Pinch" });
        var boulder = new Boulder { WallId = section.Id, Name = "Red one", CreatedByUserId = h.Owner.Id };
        db.AddRange(boulder, new BoulderHold { BoulderId = boulder.Id, HoldId = holds[0].Id, Type = HoldType.Normal });
        AddModels(db, section.Id);
        await db.SaveChangesAsync();
        return section.Id;
    }

    private static void AddModels(BlocwerkDbContext db, Guid wallId)
    {
        var active = new WallGeometryModel { WallId = wallId, Json = "{}", Source = "active", IsActive = true };
        var old = new WallGeometryModel { WallId = wallId, Json = "{}", Source = "old" };
        db.WallGeometryModels.AddRange(active, old);
        db.WallGeometryTextures.Add(new WallGeometryTexture { GeometryModelId = active.Id, FacetId = "A1", StoredPath = "a" });
        db.WallGeometryTextures.Add(new WallGeometryTexture { GeometryModelId = old.Id, FacetId = "O1", StoredPath = "o" });
        db.WallGeometrySplats.Add(new WallGeometrySplat { GeometryModelId = active.Id, StoredPath = "s", FrameJson = "{}" });
        db.WallGeometrySplats.Add(new WallGeometrySplat { GeometryModelId = old.Id, StoredPath = "s2", FrameJson = "{}" });
    }
}
