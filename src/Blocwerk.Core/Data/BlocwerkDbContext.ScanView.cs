// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>Model configuration of the scan imagery behind the photo viewer. Strictly additive.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<WallScanZoom> WallScanZooms => Set<WallScanZoom>();

    public DbSet<WallScanMesh> WallScanMeshes => Set<WallScanMesh>();

    public DbSet<WallScanFile> WallScanFiles => Set<WallScanFile>();

    private static void ConfigureScanView(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WallScanZoom>(entity =>
        {
            entity.HasOne(z => z.Panel).WithMany().HasForeignKey(z => z.PanelId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(z => z.GeometryModel).WithMany().HasForeignKey(z => z.GeometryModelId).OnDelete(DeleteBehavior.SetNull);
            entity.Property(z => z.CameraJson).HasColumnType("text");
            entity.HasIndex(z => new { z.PanelId, z.PhotoSha256 }).IsUnique();
        });

        modelBuilder.Entity<WallScanMesh>(entity =>
        {
            entity.HasOne(m => m.GeometryModel).WithMany().HasForeignKey(m => m.GeometryModelId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(m => m.UpdateSession).WithMany().HasForeignKey(m => m.UpdateSessionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(m => m.GeometryModelId).IsUnique().HasFilter("\"UpdateSessionId\" IS NULL");
            entity.HasIndex(m => m.UpdateSessionId).IsUnique();
        });

        modelBuilder.Entity<WallScanFile>(entity =>
        {
            entity.HasOne(f => f.Zoom).WithMany().HasForeignKey(f => f.ZoomId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(f => f.Mesh).WithMany().HasForeignKey(f => f.MeshId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(f => f.Sha256);
            entity.ToTable(t => t.HasCheckConstraint(
                "CK_WallScanFiles_Owner", "(\"ZoomId\" IS NULL) <> (\"MeshId\" IS NULL)"));
        });
    }
}
