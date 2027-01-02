// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>Hold scans kept on the site.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<HoldScan> HoldScans => Set<HoldScan>();

    public DbSet<HoldScanAllowance> HoldScanAllowances => Set<HoldScanAllowance>();

    private static void ConfigureHoldScans(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<HoldScan>(entity =>
        {
            entity.HasKey(s => new { s.UserId, s.Id });
            entity.HasIndex(s => s.Folder).IsUnique();

            // Restrict: a row that went with its account would leave its files with nothing that names them.
            entity.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<HoldScanAllowance>(entity =>
        {
            entity.HasKey(a => a.UserId);
            entity.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
