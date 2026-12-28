// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>The discussions about boulders' grades.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<GradeDiscussion> GradeDiscussions => Set<GradeDiscussion>();

    public DbSet<GradeDiscussionMessage> GradeDiscussionMessages => Set<GradeDiscussionMessage>();

    private static void ConfigureGradeDiscussions(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GradeDiscussion>(entity =>
        {
            entity.HasOne(d => d.Boulder)
                .WithMany()
                .HasForeignKey(d => d.BoulderId)
                .OnDelete(DeleteBehavior.Cascade);

            // One open discussion per boulder and number of laps.
            entity.HasIndex(d => new { d.BoulderId, d.Lap })
                .IsUnique()
                .HasFilter("\"ResolvedAt\" IS NULL");
            entity.HasIndex(d => d.BoulderId);
        });

        modelBuilder.Entity<GradeDiscussionMessage>(entity =>
        {
            entity.HasOne(m => m.Discussion)
                .WithMany(d => d.Messages)
                .HasForeignKey(m => m.DiscussionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(m => m.User)
                .WithMany()
                .HasForeignKey(m => m.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<Boulder>()
                .WithMany()
                .HasForeignKey(m => m.BoulderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(m => m.DiscussionId);
            entity.HasIndex(m => m.BoulderId);
            entity.HasIndex(m => m.UserId);
            entity.HasIndex(m => new { m.UserId, m.ClientRequestId })
                .IsUnique()
                .HasFilter("\"ClientRequestId\" IS NOT NULL");
        });
    }
}
