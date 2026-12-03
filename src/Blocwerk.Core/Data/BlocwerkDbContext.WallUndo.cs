// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>Model configuration for the undo records of wall updates.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<WallUpdateRecord> WallUpdateRecords => Set<WallUpdateRecord>();

    private static void ConfigureWallUndo(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WallUpdateRecord>(entity =>
        {
            entity.HasOne(r => r.Wall)
                .WithMany()
                .HasForeignKey(r => r.WallId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(r => new { r.WallId, r.ToGeneration }).IsUnique();
            entity.Property(r => r.BeforeJson).HasColumnType("text");
            entity.Property(r => r.AfterJson).HasColumnType("text");
            entity.Property(r => r.UndoSummaryJson).HasColumnType("text");
        });
    }
}
