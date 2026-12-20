// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>Model configuration of gyms (<see cref="Gym"/>, <see cref="GymMember"/>, <see cref="GymLogEntry"/>) and of a wall's gym. Strictly additive.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<Gym> Gyms => Set<Gym>();

    public DbSet<GymMember> GymMembers => Set<GymMember>();

    public DbSet<GymLogEntry> GymLog => Set<GymLogEntry>();

    /// <remarks>
    /// A role goes with its gym and with its person. A wall outlives its gym as a home wall of its owner. An erased
    /// account keeps its row, and so a gym nobody else could take (<c>GymErasure</c>).
    /// </remarks>
    private static void ConfigureGyms(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Gym>(entity =>
        {
            entity.HasIndex(g => g.Name);
            entity.HasOne(g => g.Owner).WithMany().HasForeignKey(g => g.OwnerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(g => g.ExternalGym).WithMany().HasForeignKey(g => g.ExternalGymId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<GymMember>(entity =>
        {
            entity.HasKey(m => new { m.GymId, m.UserId });
            entity.HasIndex(m => m.UserId);
            entity.HasOne(m => m.Gym).WithMany(g => g.Members).HasForeignKey(m => m.GymId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(m => m.User).WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<GymLogEntry>(entity =>
        {
            entity.HasIndex(e => new { e.GymId, e.Timestamp });
            entity.HasOne(e => e.Gym).WithMany().HasForeignKey(e => e.GymId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Wall>()
            .HasOne(w => w.Gym).WithMany(g => g.Walls).HasForeignKey(w => w.GymId).OnDelete(DeleteBehavior.SetNull);
    }
}
