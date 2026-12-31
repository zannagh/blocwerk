// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Blocwerk.Core.Data;

/// <summary>The walls' own versions of products, and the lists both they and the products store as JSON.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<WallHoldProduct> WallHoldProducts => Set<WallHoldProduct>();

    private static void ConfigureWallHoldProducts(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<HoldProduct>(entity =>
        {
            JsonList(entity.Property(p => p.SetMembers));
            JsonList(entity.Property(p => p.Prices));
        });

        modelBuilder.Entity<WallHoldProduct>(entity =>
        {
            entity.HasIndex(o => new { o.WallId, o.ProductId }).IsUnique();
            entity.HasOne<Wall>().WithMany().HasForeignKey(o => o.WallId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<HoldProduct>().WithMany().HasForeignKey(o => o.ProductId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(o => o.ChangedByUserId).OnDelete(DeleteBehavior.SetNull);
            entity.Property(o => o.Version).IsConcurrencyToken();
            JsonList(entity.Property(o => o.SetMembers));
            JsonList(entity.Property(o => o.Prices));
        });
    }

    private static void JsonList<T>(PropertyBuilder<List<T>?> property) => property.HasConversion(
        v => v == null ? null : JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
        v => v == null ? null : JsonSerializer.Deserialize<List<T>>(v, (JsonSerializerOptions?)null),
        new ValueComparer<List<T>?>(
            (a, b) => a == null ? b == null : b != null && a.SequenceEqual(b),
            v => v == null ? 0 : v.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
            v => v == null ? null : v.ToList()));
}
