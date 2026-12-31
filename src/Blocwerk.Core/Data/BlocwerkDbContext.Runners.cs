// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>
/// Model configuration of the 3D runners (GPU machines that pull splat training) and their job
/// queue. Strictly additive, in its own partial like the capture tables.
/// </summary>
public partial class BlocwerkDbContext
{
    public DbSet<GpuRunner> GpuRunners => Set<GpuRunner>();

    public DbSet<GpuRunnerWall> GpuRunnerWalls => Set<GpuRunnerWall>();

    public DbSet<GpuRunnerGym> GpuRunnerGyms => Set<GpuRunnerGym>();

    public DbSet<GpuJob> GpuJobs => Set<GpuJob>();

    public DbSet<GpuRunnerApproval> GpuRunnerApprovals => Set<GpuRunnerApproval>();

    public DbSet<GpuRunnerFailure> GpuRunnerFailures => Set<GpuRunnerFailure>();

    /// <summary>The wake of the installation's scan computer (one row, <see cref="RunnerWakeState.SingletonId"/>).</summary>
    public DbSet<RunnerWakeState> RunnerWakeStates => Set<RunnerWakeState>();

    /// <remarks>
    /// Satellites hang off their principals with <c>WithMany()</c> (repo convention). Deleting a
    /// wall cascades its runner assignments and jobs; deleting a runner cascades its assignments and
    /// only detaches the jobs it held (they go back to the queue via the lease sweep).
    /// </remarks>
    private static void ConfigureGpuRunners(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GpuRunner>(entity =>
        {
            entity.HasOne(r => r.Owner).WithMany().HasForeignKey(r => r.OwnerUserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(r => r.KeyHash).IsUnique();
            entity.HasIndex(r => r.OwnerUserId);
        });

        modelBuilder.Entity<GpuRunnerWall>(entity =>
        {
            entity.HasKey(rw => new { rw.RunnerId, rw.WallId });
            entity.HasOne(rw => rw.Runner).WithMany().HasForeignKey(rw => rw.RunnerId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(rw => rw.Wall).WithMany().HasForeignKey(rw => rw.WallId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(rw => rw.WallId);
        });

        modelBuilder.Entity<GpuRunnerGym>(entity =>
        {
            entity.HasKey(rg => new { rg.RunnerId, rg.GymId });
            entity.HasOne(rg => rg.Runner).WithMany().HasForeignKey(rg => rg.RunnerId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(rg => rg.Gym).WithMany().HasForeignKey(rg => rg.GymId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(rg => rg.GymId);
        });

        modelBuilder.Entity<GpuJob>(entity =>
        {
            entity.HasOne(j => j.Wall).WithMany().HasForeignKey(j => j.WallId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(j => j.Capture).WithMany().HasForeignKey(j => j.CaptureId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(j => j.ClaimedByRunner).WithMany().HasForeignKey(j => j.ClaimedByRunnerId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.Property(j => j.ResultStatsJson).HasColumnType("text");
            entity.HasIndex(j => new { j.Status, j.SortAt });
            entity.HasIndex(j => j.CaptureId);
            entity.HasIndex(j => j.CompletedAt);
        });

        // Satellite rows: deleting the runner, the job or the wall drops their failures.
        modelBuilder.Entity<GpuRunnerFailure>(entity =>
        {
            entity.HasOne<GpuRunner>().WithMany().HasForeignKey(f => f.RunnerId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<GpuJob>().WithMany().HasForeignKey(f => f.JobId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(f => new { f.RunnerId, f.At });
            entity.HasIndex(f => f.JobId);
        });

        modelBuilder.Entity<GpuRunnerApproval>(entity =>
        {
            entity.HasKey(a => new { a.WallId, a.RunnerId });
            entity.HasOne(a => a.Wall).WithMany().HasForeignKey(a => a.WallId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(a => a.Runner).WithMany().HasForeignKey(a => a.RunnerId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(a => a.RunnerId);
        });
    }
}
