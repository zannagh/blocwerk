// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>Wall Training's tables. None of them leads to a wall; the walls' agreements are in the TrainingConsents part.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<TrainingInstanceSetting> TrainingInstanceSettings => Set<TrainingInstanceSetting>();

    public DbSet<TrainingGuest> TrainingGuests => Set<TrainingGuest>();

    public DbSet<TrainingAccess> TrainingAccesses => Set<TrainingAccess>();

    public DbSet<TrainingNoticeRead> TrainingNoticeReads => Set<TrainingNoticeRead>();

    public DbSet<TrainingProject> TrainingProjects => Set<TrainingProject>();

    public DbSet<TrainingBundle> TrainingBundles => Set<TrainingBundle>();

    public DbSet<TrainingExport> TrainingExports => Set<TrainingExport>();

    public DbSet<TrainingSplit> TrainingSplits => Set<TrainingSplit>();

    private static void ConfigureWallTraining(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TrainingGuest>(entity => entity.HasIndex(g => g.SecretHash).IsUnique());

        modelBuilder.Entity<TrainingInstanceSetting>(entity => entity.Property(s => s.Id).ValueGeneratedNever());

        modelBuilder.Entity<TrainingAccess>(entity =>
        {
            entity.Property(a => a.UserId).ValueGeneratedNever();
            entity.HasOne<User>().WithOne().HasForeignKey<TrainingAccess>(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TrainingNoticeRead>(entity =>
        {
            entity.Property(n => n.UserId).ValueGeneratedNever();
            entity.HasOne<User>().WithOne().HasForeignKey<TrainingNoticeRead>(n => n.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TrainingProject>(entity =>
        {
            entity.HasOne(p => p.Owner).WithMany().HasForeignKey(p => p.OwnerUserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(p => new { p.OwnerUserId, p.ImageHash });
            entity.HasOne<TrainingGuest>().WithMany().HasForeignKey(p => p.OwnerGuestId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(p => new { p.OwnerGuestId, p.ImageHash });
            entity.ToTable(t => t.HasCheckConstraint("CK_TrainingProjects_OneOwner", "\"OwnerUserId\" IS NULL OR \"OwnerGuestId\" IS NULL"));
            entity.Property(p => p.ProposalJson).HasColumnType("text");
            entity.Property(p => p.DraftJson).HasColumnType("text");

            // Every tracked write of a project checks that nobody changed it since it was read: a withdrawal committing
            // between a rename's read and its save makes the rename fail instead of writing into the withdrawn row.
            entity.Property(p => p.State).IsConcurrencyToken();
            entity.Property(p => p.UpdatedAt).IsConcurrencyToken();
        });

        modelBuilder.Entity<TrainingBundle>(entity =>
        {
            entity.HasOne(b => b.Project).WithMany().HasForeignKey(b => b.ProjectId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(b => new { b.ProjectId, b.Version }).IsUnique();
            entity.HasIndex(b => b.ConfirmedAt);
        });

        modelBuilder.Entity<TrainingExport>(entity => entity.HasIndex(e => e.At));

        // No foreign key: a photo's split stays even after the photo is gone, so its group keeps its split.
        modelBuilder.Entity<TrainingSplit>(entity => entity.Property(s => s.ProjectId).ValueGeneratedNever());
    }
}
