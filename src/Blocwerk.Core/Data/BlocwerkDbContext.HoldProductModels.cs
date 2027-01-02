// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts.Grips;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Blocwerk.Core.Data;

/// <summary>The 3D shapes of hold products.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<HoldProductModel> HoldProductModels => Set<HoldProductModel>();

    public DbSet<HoldGripPaint> HoldGripPaints => Set<HoldGripPaint>();

    private static void ConfigureHoldProductModels(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<HoldGripPaint>().HasKey(p => p.Sha256);
        modelBuilder.Entity<HoldProductModel>(entity =>
        {
            // One shared shape and one per wall for each product and hold of its set.
            entity.HasIndex(m => new { m.ProductId, m.SetMemberId }).IsUnique()
                .HasFilter("\"WallId\" IS NULL").HasDatabaseName("IX_HoldProductModels_Shared");
            entity.HasIndex(m => new { m.WallId, m.ProductId, m.SetMemberId }).IsUnique();
            entity.HasOne<Wall>().WithMany().HasForeignKey(m => m.WallId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<HoldProduct>().WithMany().HasForeignKey(m => m.ProductId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(m => m.ChangedByUserId).OnDelete(DeleteBehavior.SetNull);
            entity.Property(m => m.Version).IsConcurrencyToken();
            entity.Property(m => m.Grips).HasConversion(
                v => GripJson.Write(v),
                v => GripJson.Read(v),
                new ValueComparer<List<ShapeGrip>?>(
                    (a, b) => GripJson.Same(a, b),
                    v => (GripJson.Write(v) ?? string.Empty).GetHashCode(),
                    v => GripJson.Read(GripJson.Write(v))));
        });
    }
}
