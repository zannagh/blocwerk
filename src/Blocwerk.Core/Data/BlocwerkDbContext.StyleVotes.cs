// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>The votes on what gyms' boulders are like.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<BoulderStyleVote> BoulderStyleVotes => Set<BoulderStyleVote>();

    private static void ConfigureStyleVote(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BoulderStyleVote>(entity =>
        {
            entity.HasOne(v => v.Boulder)
                .WithMany()
                .HasForeignKey(v => v.BoulderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(v => v.User)
                .WithMany()
                .HasForeignKey(v => v.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(v => new { v.BoulderId, v.UserId }).IsUnique();
        });
    }
}
