// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>Model configuration of <see cref="WallFormerGuest"/>. Strictly additive.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<WallFormerGuest> WallFormerGuests => Set<WallFormerGuest>();

    private static void ConfigureFormerGuests(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WallFormerGuest>(entity =>
        {
            entity.HasKey(g => new { g.WallId, g.UserId });
            entity.HasOne(g => g.Wall).WithMany().HasForeignKey(g => g.WallId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(g => g.User).WithMany().HasForeignKey(g => g.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
