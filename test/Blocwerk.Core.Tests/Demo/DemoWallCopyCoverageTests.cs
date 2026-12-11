// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Demo;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// Every table that hangs off a wall is either copied into a demo, made new for it, or dropped on purpose
/// (<see cref="DemoWallCopyPlan"/>), so a new table fails here until somebody decides. A table hangs off a wall when it
/// has a <c>WallId</c> or a foreign key to a table that does; people's own tables are reached only through the wall's.
/// Every column of a copied table that names a user is one the no-real-user test checks.
/// </summary>
public sealed class DemoWallCopyCoverageTests
{
    /// <summary>The user columns of copied tables that <c>DemoWallPrivacyTests</c> reads on the demo wall.</summary>
    private static readonly string[] CheckedUserColumns =
    [
        "Wall.OwnerId", "Wall.StagedByUserId", "Wall.MaintenanceByUserId", "Wall.LookOverCompletedByUserId",
        "WallPanel.StagedByUserId", "HoldLink.CreatedByUserId", "Boulder.CreatedByUserId", "BoulderSetter.UserId",
        "Attempt.UserId", "BoulderRating.UserId", "WallGeometryModel.CreatedByUserId",
    ];

    [Fact]
    public void EveryWallTable_IsCopiedMadeNewOrDropped_AndInOneListOnly()
    {
        var linked = WallLinkedTypes();
        var listed = DemoWallCopyPlan.Copied.Concat(DemoWallCopyPlan.MadeNew).Concat(DemoWallCopyPlan.Dropped).ToList();

        var problems = linked.Where(t => !listed.Contains(t)).Select(t => $"{t.Name}: hangs off a wall; copy it or drop it in DemoWallCopyPlan")
            .Concat(listed.Where(t => !linked.Contains(t)).Select(t => $"{t.Name}: listed in DemoWallCopyPlan but does not hang off a wall"))
            .Concat(listed.GroupBy(t => t).Where(g => g.Count() > 1).Select(g => $"{g.Key.Name}: in more than one list"))
            .ToList();
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void EveryUserColumnOfACopiedTable_IsChecked()
    {
        using var db = ModelContext();
        var columns = DemoWallCopyPlan.Copied
            .Select(t => db.Model.FindEntityType(t)!)
            .SelectMany(e => e.GetProperties().Where(p => NamesAUser(e, p)).Select(p => $"{e.ClrType.Name}.{p.Name}"))
            .Order()
            .ToList();

        Assert.Equal(CheckedUserColumns.Order(), columns);
    }

    private static bool NamesAUser(IEntityType entity, IProperty property) =>
        (property.ClrType == typeof(Guid) || property.ClrType == typeof(Guid?))
        && (property.Name.EndsWith("UserId", StringComparison.Ordinal) || property.Name == nameof(Wall.OwnerId)
            || entity.GetForeignKeys().Any(fk => fk.PrincipalEntityType.ClrType == typeof(User) && fk.Properties.Contains(property)));

    private static HashSet<Type> WallLinkedTypes()
    {
        using var db = ModelContext();
        var entities = db.Model.GetEntityTypes().Where(e => !e.IsOwned()).ToList();
        var linked = entities.Where(e => e.ClrType == typeof(Wall) || e.FindProperty("WallId") is not null).ToHashSet();
        for (var grown = true; grown;)
        {
            var reach = entities.Where(e => !linked.Contains(e) && e.GetForeignKeys().Any(fk =>
                linked.Contains(fk.PrincipalEntityType) && fk.PrincipalEntityType.ClrType != typeof(User))).ToList();
            linked.UnionWith(reach);
            grown = reach.Count > 0;
        }

        return [.. linked.Select(e => e.ClrType)];
    }

    // The model only: no connection is opened.
    private static BlocwerkDbContext ModelContext() =>
        new(new DbContextOptionsBuilder<BlocwerkDbContext>().UseNpgsql("Host=unused").Options);
}
