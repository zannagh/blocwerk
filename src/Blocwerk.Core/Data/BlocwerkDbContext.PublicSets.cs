// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Linq.Expressions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>
/// What a context stamped <see cref="PublicOnly"/> can read, set by set. A named query filter sits on every entity of the
/// model: the few sets the public documents are built from are narrowed to public walls (and, for boulders, to what a
/// visitor may see), and every other set is closed, so a read that forgot its own predicate, or a path through a
/// navigation (a wall to its members to their user), finds no row and never a person. A new entity is closed until
/// someone adds it to <see cref="PublicReadableSets"/>. The filter is off on every other context; a bare
/// <c>IgnoreQueryFilters()</c> lifts it like the others.
/// </summary>
public partial class BlocwerkDbContext
{
    /// <summary>The name of the public-only query filter.</summary>
    public const string PublicOnlyFilter = "PublicOnly";

    /// <summary>The name of the query filter that closes the public-readable sets while the instance switch is off.</summary>
    public const string PublicClosedFilter = "PublicClosed";

    /// <summary>
    /// The entity types a public-only context may read: the wall itself and what the public documents list. Everything
    /// else in the model is closed to such a context.
    /// </summary>
    public static IReadOnlyList<Type> PublicReadableSets { get; } =
    [
        typeof(Wall), typeof(WallPanel), typeof(WallSegment), typeof(Hold), typeof(HoldLink), typeof(WallStyle),
        typeof(WallHoldType), typeof(Boulder), typeof(BoulderHold), typeof(WallGeometryModel),
        typeof(WallGeometryTexture), typeof(WallGeometrySplat), typeof(Gym),
    ];

    // A wall in update mode is closed to a public reader, as it is to its members: every set says so with the flag.
    private void ConfigurePublicOnlySets(ModelBuilder modelBuilder)
    {
        OpenToPublic<WallPanel>(modelBuilder, p => !PublicOnly || Walls.Any(w => (w.Kind == WallKind.Board || w.Id == OpenSectionId) && (w.IsPublic || (w.Gym != null && !w.Gym.IsHidden)) && !w.UnderMaintenance && w.Id == p.WallId));
        OpenToPublic<WallSegment>(modelBuilder, s => !PublicOnly || Walls.Any(w => (w.Kind == WallKind.Board || w.Id == OpenSectionId) && (w.IsPublic || (w.Gym != null && !w.Gym.IsHidden)) && !w.UnderMaintenance && w.Id == s.WallId));
        OpenToPublic<Hold>(modelBuilder, h => !PublicOnly || Walls.Any(w => (w.Kind == WallKind.Board || w.Id == OpenSectionId) && (w.IsPublic || (w.Gym != null && !w.Gym.IsHidden)) && !w.UnderMaintenance && w.Id == h.WallId));
        OpenToPublic<HoldLink>(modelBuilder, l => !PublicOnly || Walls.Any(w => (w.Kind == WallKind.Board || w.Id == OpenSectionId) && (w.IsPublic || (w.Gym != null && !w.Gym.IsHidden)) && !w.UnderMaintenance && w.Id == l.WallId));
        OpenToPublic<WallStyle>(modelBuilder, s => !PublicOnly || Walls.Any(w => (w.Kind == WallKind.Board || w.Id == OpenSectionId) && (w.IsPublic || (w.Gym != null && !w.Gym.IsHidden)) && !w.UnderMaintenance && w.Id == s.WallId));
        OpenToPublic<WallHoldType>(modelBuilder, t => !PublicOnly || Walls.Any(w => (w.Kind == WallKind.Board || w.Id == OpenSectionId) && (w.IsPublic || (w.Gym != null && !w.Gym.IsHidden)) && !w.UnderMaintenance && w.Id == t.WallId));

        // A visitor sees published, unarchived boulders only, and the holds of those.
        OpenToPublic<Boulder>(modelBuilder, b => !PublicOnly
            || (!b.IsDraft && !b.IsArchived && Walls.Any(w => (w.Kind == WallKind.Board || w.Id == OpenSectionId) && (w.IsPublic || (w.Gym != null && !w.Gym.IsHidden)) && !w.UnderMaintenance && w.Id == b.WallId)));
        OpenToPublic<BoulderHold>(modelBuilder, h => !PublicOnly
            || Boulders.Any(b => b.Id == h.BoulderId && !b.IsDraft && !b.IsArchived
                && Walls.Any(w => (w.Kind == WallKind.Board || w.Id == OpenSectionId) && (w.IsPublic || (w.Gym != null && !w.Gym.IsHidden)) && !w.UnderMaintenance && w.Id == b.WallId)));

        // The active 3D model and its files only.
        OpenToPublic<WallGeometryModel>(modelBuilder, m => !PublicOnly
            || (m.IsActive && Walls.Any(w => (w.Kind == WallKind.Board || w.Id == OpenSectionId) && (w.IsPublic || (w.Gym != null && !w.Gym.IsHidden)) && !w.UnderMaintenance && w.Id == m.WallId)));
        OpenToPublic<WallGeometryTexture>(modelBuilder, t => !PublicOnly
            || WallGeometryModels.Any(m => m.Id == t.GeometryModelId && m.IsActive && Walls.Any(w => (w.Kind == WallKind.Board || w.Id == OpenSectionId) && (w.IsPublic || (w.Gym != null && !w.Gym.IsHidden)) && !w.UnderMaintenance && w.Id == m.WallId)));
        OpenToPublic<WallGeometrySplat>(modelBuilder, s => !PublicOnly
            || WallGeometryModels.Any(m => m.Id == s.GeometryModelId && m.IsActive && Walls.Any(w => (w.Kind == WallKind.Board || w.Id == OpenSectionId) && (w.IsPublic || (w.Gym != null && !w.Gym.IsHidden)) && !w.UnderMaintenance && w.Id == m.WallId)));

        // A gym's walls are public through it, so the wall filters read it: never a hidden one.
        OpenToPublic<Gym>(modelBuilder, g => !PublicOnly || !g.IsHidden);

        CloseTheRest(modelBuilder);
        CloseWhileSwitchedOff(modelBuilder);
    }

    private static void OpenToPublic<T>(ModelBuilder modelBuilder, Expression<Func<T, bool>> filter)
        where T : class =>
        modelBuilder.Entity<T>().HasQueryFilter(PublicOnlyFilter, filter);

    // With the instance switch off a public-only context answers nothing from the sets it could otherwise read (the
    // wall's own filter says the same for walls, and every other set is closed to it anyway): `!PublicClosed`, built for
    // the runtime type, as a filter of its own beside the public-only one.
    private void CloseWhileSwitchedOff(ModelBuilder modelBuilder)
    {
        var closed = Expression.Property(Expression.Constant(this), nameof(PublicClosed));
        foreach (var type in PublicReadableSets.Where(t => t != typeof(Wall)))
        {
            modelBuilder.Entity(type).Metadata.SetQueryFilter(
                PublicClosedFilter, Expression.Lambda(Expression.Not(closed), Expression.Parameter(type, "e")));
        }
    }

    // Every other entity answers nothing to a public-only context: `!PublicOnly`, built for the runtime type.
    private void CloseTheRest(ModelBuilder modelBuilder)
    {
        var open = new HashSet<Type>(PublicReadableSets);
        var publicOnly = Expression.Property(Expression.Constant(this), nameof(PublicOnly));
        foreach (var type in modelBuilder.Model.GetEntityTypes().Where(t => t.BaseType is null && !t.IsOwned()).ToList())
        {
            if (open.Contains(type.ClrType))
            {
                continue;
            }

            var parameter = Expression.Parameter(type.ClrType, "e");
            var filter = Expression.Lambda(Expression.Not(publicOnly), parameter);
            type.SetQueryFilter(PublicOnlyFilter, filter);
        }
    }
}
