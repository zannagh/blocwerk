// <copyright file="BlocwerkDbContext.CaptureDetections.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>Model configuration of the stored capture-photo detections.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<CaptureDetectionRecord> CaptureDetectionRecords => Set<CaptureDetectionRecord>();

    private static void ConfigureCaptureDetections(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CaptureDetectionRecord>(entity =>
        {
            entity.HasKey(r => new { r.StoredPath, r.Detector });
            entity.Property(r => r.DetectionsJson).HasColumnType("text");
        });
    }
}
