// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>The walls' own boulder styles.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<WallStyle> WallStyles => Set<WallStyle>();

    private static void ConfigureWallStyles(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WallStyle>(entity =>
        {
            entity.HasOne<Wall>().WithMany().HasForeignKey(s => s.WallId).OnDelete(DeleteBehavior.Cascade);

            // One bit per style and wall: two admins adding at once cannot end up sharing one.
            entity.HasIndex(s => new { s.WallId, s.Flag }).IsUnique();
            entity.HasIndex(s => new { s.WallId, s.NormalizedName }).IsUnique();
        });
    }
}
