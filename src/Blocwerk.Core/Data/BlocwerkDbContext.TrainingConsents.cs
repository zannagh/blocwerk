// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>Which walls' owners agreed to training photos, and which training photo came from which panel.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<WallTrainingConsent> WallTrainingConsents => Set<WallTrainingConsent>();

    private static void ConfigureTrainingConsents(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WallTrainingConsent>(entity =>
        {
            entity.Property(c => c.WallId).ValueGeneratedNever();
            entity.HasOne(c => c.Wall).WithOne().HasForeignKey<WallTrainingConsent>(c => c.WallId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>().WithMany().HasForeignKey(c => c.GivenByUserId).OnDelete(DeleteBehavior.Cascade);
        });

        // No foreign keys: a training photo is no part of a wall. TrainingWallConsents.EndAsync takes the photos back
        // before their wall goes. One training photo per panel photo, however often the owner taps.
        modelBuilder.Entity<TrainingProject>(entity =>
        {
            entity.HasIndex(p => p.SourceWallId);
            entity.HasIndex(p => p.SourcePanelId).IsUnique();
        });
    }
}
