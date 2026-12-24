// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.ScanView;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Tests.ScanImport.Viewer;

/// <summary>
/// The live scan mesh among a model's versions, and the way back from them: the Down migration keeps exactly that one
/// mesh per model, so the one-per-model index of before fits again.
/// </summary>
public sealed class ScanViewerMigrationTests
{
    private const string Before = "20261204202851_AddLookOverLooksUnchanged";

    [PostgresFact]
    public async Task TheLiveMesh_IsTheNewestApplied_AndTheDownMigrationKeepsOnlyIt()
    {
        using var pg = PostgresTestDatabase.Create();
        await using var db = pg.CreateContext();
        var (wallId, meshes) = await SeedAsync(db);

        Assert.Equal(meshes["applied last"], await ScanViewLiveMesh.IdAsync(db, wallId, CancellationToken.None));

        await db.GetService<IMigrator>().MigrateAsync(Before);
        var left = await db.Database.SqlQuery<Guid>($"SELECT \"Id\" AS \"Value\" FROM \"WallScanMeshes\"").ToListAsync();
        Assert.Equal([meshes["applied last"]], left);

        await db.GetService<IMigrator>().MigrateAsync();
        Assert.Equal(meshes["applied last"], await ScanViewLiveMesh.IdAsync(db, wallId, CancellationToken.None));
    }

    [SkippableTheory]
    [Trait("Db", "Postgres")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoMeshesOfEqualTimes_TheLowerIdWins_InTheCodeAndInTheDownMigration(bool postgres)
    {
        Skip.If(postgres && !PostgresTestDatabase.Enabled, PostgresTestDatabase.SkipReason);
        using var h = new WallTestHarness(postgres ? PostgresTestDatabase.Create() : null);
        await using var db = h.CreateContext();
        var user = new User { Identifier = "owner@test", DisplayName = "Owner" };
        var wall = new Wall { Name = "Attic", OwnerId = user.Id };
        var model = new WallGeometryModel { WallId = wall.Id, Json = "{}", SchemaVersion = 1, Source = "test", IsActive = true };
        db.AddRange(user, wall, model, new WallMember { WallId = wall.Id, UserId = user.Id, Role = WallRole.Admin });
        var at = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var (low, high) = (Guid.Parse("10000000-0000-0000-0000-0000000000ff"), Guid.Parse("20000000-0000-0000-0000-000000000001"));
        foreach (var id in new[] { high, low })
        {
            db.WallScanMeshes.Add(new WallScanMesh { Id = id, GeometryModelId = model.Id, TextureWidth = 64, TextureHeight = 32, CreatedAt = at });
        }

        db.CurrentUserId = user.Id;
        await db.SaveChangesAsync();

        Assert.Equal(low, await ScanViewLiveMesh.IdAsync(db, wall.Id, CancellationToken.None));
        if (postgres)
        {
            await db.GetService<IMigrator>().MigrateAsync(Before);
            Assert.Equal([low], await db.Database.SqlQuery<Guid>($"SELECT \"Id\" AS \"Value\" FROM \"WallScanMeshes\"").ToListAsync());
            await db.GetService<IMigrator>().MigrateAsync();
        }
    }

    /// <summary>
    /// One model with five meshes: one stored without an update (oldest), two of applied updates, one of an applied update
    /// that was undone (newest of all), and one staged with the open update.
    /// </summary>
    private static async Task<(Guid WallId, Dictionary<string, Guid> Meshes)> SeedAsync(BlocwerkDbContext db)
    {
        var user = new User { Identifier = "owner@test", DisplayName = "Owner" };
        var wall = new Wall { Name = "Attic", OwnerId = user.Id };
        var model = new WallGeometryModel { WallId = wall.Id, Json = "{}", SchemaVersion = 1, Source = "test", IsActive = true };
        db.AddRange(user, wall, model, new WallMember { WallId = wall.Id, UserId = user.Id, Role = WallRole.Admin });
        var t = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var meshes = new Dictionary<string, Guid> { ["no update"] = Mesh(db, model.Id, null, t) };
        foreach (var (name, days, status, undone) in new[]
        {
            ("applied first", 1, WallUpdateSessionStatus.Promoted, false),
            ("applied last", 2, WallUpdateSessionStatus.Promoted, false),
            ("undone", 3, WallUpdateSessionStatus.Promoted, true),
            ("staged", 4, WallUpdateSessionStatus.Open, false),
        })
        {
            var session = WallUpdateSessions.Open(db, wall.Id, days + 1, user.Id);
            (session.Status, session.ClosedAt) = (status, status == WallUpdateSessionStatus.Open ? null : t.AddDays(days));
            if (undone)
            {
                db.WallUpdateRecords.Add(new WallUpdateRecord { WallId = wall.Id, SessionId = session.Id, UndoneAt = t.AddDays(days + 1) });
            }

            meshes[name] = Mesh(db, model.Id, session.Id, t.AddDays(days));
        }

        db.CurrentUserId = user.Id;
        await db.SaveChangesAsync();
        return (wall.Id, meshes);
    }

    private static Guid Mesh(BlocwerkDbContext db, Guid modelId, Guid? sessionId, DateTimeOffset at)
    {
        var mesh = new WallScanMesh { GeometryModelId = modelId, UpdateSessionId = sessionId, TextureWidth = 64, TextureHeight = 32, CreatedAt = at };
        db.WallScanMeshes.Add(mesh);
        return mesh.Id;
    }
}
