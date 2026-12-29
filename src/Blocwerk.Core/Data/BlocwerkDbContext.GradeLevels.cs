// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>Gyms' own grades.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<GymGradeLevel> GymGradeLevels => Set<GymGradeLevel>();

    private static void ConfigureGradeLevels(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GymGradeLevel>(entity =>
        {
            entity.HasOne(l => l.Gym).WithMany().HasForeignKey(l => l.GymId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(l => new { l.GymId, l.Position });
        });

        // The app never deletes a used level; this only lets a gym's own removal through.
        modelBuilder.Entity<Boulder>().HasOne<GymGradeLevel>().WithMany().HasForeignKey(b => b.GradeLevelId).OnDelete(DeleteBehavior.SetNull);
    }
}
