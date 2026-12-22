// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>Model configuration of content reports (<see cref="ContentReport"/>). Strictly additive.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<ContentReport> ContentReports => Set<ContentReport>();

    /// <remarks>
    /// Gone with its wall or gym, and with its reporter. The wall index serves the wall admins' queue, the status index the app
    /// admins' one, and the reporter index the daily limit and the duplicate check.
    /// </remarks>
    private static void ConfigureReports(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ContentReport>(entity =>
        {
            entity.HasIndex(r => new { r.WallId, r.Status });
            entity.HasIndex(r => r.Status);
            entity.HasIndex(r => new { r.ReporterId, r.CreatedAt });

            entity.HasOne(r => r.Wall)
                .WithMany()
                .HasForeignKey(r => r.WallId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(r => r.Gym)
                .WithMany()
                .HasForeignKey(r => r.GymId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(r => r.Reporter)
                .WithMany()
                .HasForeignKey(r => r.ReporterId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
