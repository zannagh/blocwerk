// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>The walls' own hold types.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<WallHoldType> WallHoldTypes => Set<WallHoldType>();

    private static void ConfigureWallHoldTypes(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WallHoldType>(entity =>
        {
            entity.HasOne<Wall>().WithMany().HasForeignKey(t => t.WallId).OnDelete(DeleteBehavior.Cascade);

            // One bit per hold type and wall: two admins adding at once cannot end up sharing one.
            entity.HasIndex(t => new { t.WallId, t.Flag }).IsUnique();
            entity.HasIndex(t => new { t.WallId, t.NormalizedName }).IsUnique();
        });
    }
}
