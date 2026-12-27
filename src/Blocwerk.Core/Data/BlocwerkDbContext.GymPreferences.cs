// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>A person's own settings per gym: the gyms they starred and the filter they left on a map. Strictly additive.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<GymFavourite> GymFavourites => Set<GymFavourite>();

    public DbSet<GymMapFilterMemory> GymMapFilterMemories => Set<GymMapFilterMemory>();

    // Both go with their person and with their gym.
    private static void ConfigureGymPreferences(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GymFavourite>(entity =>
        {
            entity.HasOne(f => f.User).WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(f => f.Gym).WithMany().HasForeignKey(f => f.GymId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(f => new { f.UserId, f.GymId }).IsUnique();
            entity.HasIndex(f => f.GymId);
        });
        modelBuilder.Entity<GymMapFilterMemory>(entity =>
        {
            entity.HasOne(m => m.User).WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(m => m.Gym).WithMany().HasForeignKey(m => m.GymId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(m => new { m.UserId, m.GymId }).IsUnique();
            entity.HasIndex(m => m.GymId);
        });
    }
}
