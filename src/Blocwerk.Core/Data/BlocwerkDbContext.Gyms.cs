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

    public DbSet<GymInvitation> GymInvitations => Set<GymInvitation>();

    public DbSet<GymBar> GymBars => Set<GymBar>();

    public DbSet<GymRequest> GymRequests => Set<GymRequest>();

    public DbSet<GymClaim> GymClaims => Set<GymClaim>();

    /// <summary>Requests for one more home wall; decided beside the gym requests.</summary>
    public DbSet<WallRequest> WallRequests => Set<WallRequest>();

    public DbSet<GymAscent> GymAscents => Set<GymAscent>();

    /// <summary>The filter that leaves deleted gyms out.</summary>
    public const string RemovedGymsFilter = "RemovedGyms";

    /// <summary>The check that a session names a wall, a gym or neither, never both.</summary>
    public const string SessionPlaceConstraint = "CK_ClimbingSessions_WallOrGym";

    /// <summary>The unique index that lets a person have one past session open for logging.</summary>
    public const string OneLoggingIndex = "IX_ClimbingSessions_UserId_LoggingOpen";

    /// <summary>The check that a climb logged without a gym names none.</summary>
    public const string AscentWithoutGymConstraint = "CK_GymAscents_WithoutGym";

    /// <remarks>
    /// A role goes with its gym and with its person. A wall outlives its gym as a home wall of its owner. An erased
    /// account keeps its row, and so a gym nobody else could take (<c>GymErasure</c>). A climb logged by grade outlives
    /// its gym; a gym session goes with it, and a session is on a wall, in a gym or in no place, never in both. A climb
    /// logged without a gym says so itself (<see cref="GymAscent.WithoutGym"/>): no gym alone also means a deleted one.
    /// </remarks>
    private static void ConfigureGyms(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Gym>(entity =>
        {
            entity.HasIndex(g => g.Name);
            entity.HasOne(g => g.Owner).WithMany().HasForeignKey(g => g.OwnerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(g => g.ExternalGym).WithMany().HasForeignKey(g => g.ExternalGymId).OnDelete(DeleteBehavior.SetNull);

            // A deleted gym is in no list and behind no door; who names it in a climber's own log ignores this.
            entity.HasQueryFilter(RemovedGymsFilter, g => g.RemovedAt == null);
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
        });
        modelBuilder.Entity<GymBar>(entity =>
        {
            entity.HasKey(b => new { b.GymId, b.UserId });
            entity.HasIndex(b => b.Id).IsUnique();
            entity.HasIndex(b => b.UserId);
            entity.HasIndex(b => b.BarredById);
            entity.HasOne(b => b.Gym).WithMany().HasForeignKey(b => b.GymId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(b => b.User).WithMany().HasForeignKey(b => b.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(b => b.BarredBy).WithMany().HasForeignKey(b => b.BarredById).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<GymInvitation>(entity =>
        {
            entity.HasIndex(i => i.TokenHash).IsUnique();
            entity.HasIndex(i => i.GymId);
            entity.HasIndex(i => i.InvitedById);
            entity.HasOne(i => i.Gym).WithMany().HasForeignKey(i => i.GymId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(i => i.InvitedBy).WithMany().HasForeignKey(i => i.InvitedById).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<GymRequest>(entity =>
        {
            entity.Property(r => r.Name).HasMaxLength(Gym.NameMaxLength);
            entity.Property(r => r.Address).HasMaxLength(Gym.AddressMaxLength);
            entity.Property(r => r.Website).HasMaxLength(GymRequest.WebsiteMaxLength);
            entity.Property(r => r.Reason).HasMaxLength(GymRequest.ReasonMaxLength);
            entity.Property(r => r.Answer).HasMaxLength(GymRequest.AnswerMaxLength);
            entity.HasIndex(r => new { r.UserId, r.CreatedAt });
            entity.HasIndex(r => new { r.Status, r.CreatedAt });
            entity.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(r => r.Gym).WithMany().HasForeignKey(r => r.GymId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<WallRequest>(entity =>
        {
            entity.Property(r => r.Reason).HasMaxLength(WallRequest.ReasonMaxLength);
            entity.Property(r => r.Answer).HasMaxLength(WallRequest.AnswerMaxLength);
            entity.HasIndex(r => new { r.UserId, r.CreatedAt });
            entity.HasIndex(r => new { r.Status, r.CreatedAt });
            entity.HasIndex(r => r.UserId, "IX_WallRequests_UserId_Waiting").IsUnique().HasFilter("\"Status\" = 0");
            entity.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<GymClaim>(entity =>
        {
            entity.Property(c => c.Reason).HasMaxLength(GymClaim.ReasonMaxLength);
            entity.Property(c => c.Answer).HasMaxLength(GymClaim.AnswerMaxLength);
            entity.HasIndex(c => new { c.UserId, c.CreatedAt });
            entity.HasIndex(c => new { c.Status, c.CreatedAt });
            entity.HasIndex(c => c.GymId);
            entity.HasIndex(c => new { c.UserId, c.GymId }).IsUnique().HasFilter("\"Status\" = 0");
            entity.HasOne(c => c.User).WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(c => c.Gym).WithMany().HasForeignKey(c => c.GymId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<GymAscent>(entity =>
        {
            entity.HasIndex(a => new { a.UserId, a.LoggedAt });
            entity.HasIndex(a => new { a.UserId, a.ClientRequestId }).IsUnique().HasFilter("\"ClientRequestId\" IS NOT NULL");
            entity.HasOne(a => a.Gym).WithMany().HasForeignKey(a => a.GymId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(a => a.Activity).WithMany().HasForeignKey(a => a.ActivityId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(a => a.ActivityId);
            entity.ToTable(t => t.HasCheckConstraint(AscentWithoutGymConstraint, "NOT (\"WithoutGym\" AND \"GymId\" IS NOT NULL)"));
        });
        modelBuilder.Entity<ClimbingSession>(entity =>
        {
            // Stated, as an optional key would stop cascading: a session still goes with its wall.
            entity.HasOne(s => s.Wall).WithMany().HasForeignKey(s => s.WallId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(s => s.Gym).WithMany().HasForeignKey(s => s.GymId).OnDelete(DeleteBehavior.Cascade);

            // One past session open for logging per person: two devices opening at once save one.
            entity.HasIndex(s => s.UserId, OneLoggingIndex).IsUnique().HasFilter("\"LoggingOpenedAt\" IS NOT NULL");
            entity.ToTable(t => t.HasCheckConstraint(SessionPlaceConstraint, "NOT (\"WallId\" IS NOT NULL AND \"GymId\" IS NOT NULL)"));
        });
        modelBuilder.Entity<Wall>()
            .HasOne(w => w.Gym).WithMany(g => g.Walls).HasForeignKey(w => w.GymId).OnDelete(DeleteBehavior.SetNull);
    }
}
