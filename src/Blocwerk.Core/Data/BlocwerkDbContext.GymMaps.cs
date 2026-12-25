// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>Model configuration of gyms' maps. Strictly additive.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<GymPlan> GymPlans => Set<GymPlan>();

    public DbSet<GymPlanVersion> GymPlanVersions => Set<GymPlanVersion>();

    public DbSet<GymPlanPicture> GymPlanPictures => Set<GymPlanPicture>();

    private static void ConfigureGymMaps(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GymPlan>(entity =>
        {
            entity.HasIndex(p => p.DraftById);
            entity.HasOne(p => p.Gym).WithMany().HasForeignKey(p => p.GymId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(p => p.DraftBy).WithMany().HasForeignKey(p => p.DraftById).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<GymPlanVersion>(entity =>
        {
            entity.HasKey(v => new { v.GymId, v.Number });
            entity.HasIndex(v => v.PublishedById);
            entity.HasOne(v => v.Gym).WithMany().HasForeignKey(v => v.GymId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(v => v.PublishedBy).WithMany().HasForeignKey(v => v.PublishedById).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<GymPlanPicture>(entity =>
        {
            entity.HasKey(p => new { p.GymId, p.FloorId });
            entity.HasOne(p => p.Gym).WithMany().HasForeignKey(p => p.GymId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
