// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>Model configuration of the hashes of removed wall photos (<see cref="WallRemovedPhoto"/>).</summary>
public partial class BlocwerkDbContext
{
    public DbSet<WallRemovedPhoto> WallRemovedPhotos => Set<WallRemovedPhoto>();

    private static void ConfigureRemovedPhotos(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WallRemovedPhoto>(entity =>
        {
            entity.HasOne<Wall>().WithMany().HasForeignKey(p => p.WallId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(p => new { p.WallId, p.PhotoSha256 }).IsUnique();
        });
    }
}
