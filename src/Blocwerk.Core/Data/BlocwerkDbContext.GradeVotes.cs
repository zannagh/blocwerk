// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>The votes on boulders' grades.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<GradeVote> GradeVotes => Set<GradeVote>();

    /// <summary>The votes of the partial index on disputes.</summary>
    internal const string DisputingVotes = "NOT \"Settled\" AND \"Against\" IS NOT NULL AND \"Grade\" <> \"Against\"";

    private static void ConfigureGradeVote(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GradeVote>(entity =>
        {
            entity.HasOne(v => v.Boulder)
                .WithMany()
                .HasForeignKey(v => v.BoulderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(v => v.User)
                .WithMany()
                .HasForeignKey(v => v.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            // The app never deletes a level somebody voted in; this only lets a gym's own removal through.
            entity.HasOne<GymGradeLevel>()
                .WithMany()
                .HasForeignKey(v => v.LevelId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(v => new { v.BoulderId, v.UserId, v.Lap }).IsUnique();

            // What "Needs your attention" counts on every page: the open votes against a grade, however many were cast.
            entity.HasIndex(v => v.BoulderId, "IX_GradeVotes_Disputing").HasFilter(DisputingVotes);
        });
    }
}
