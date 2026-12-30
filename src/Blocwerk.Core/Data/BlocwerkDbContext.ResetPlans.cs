// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>A gym's setting plan.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<SectionResetPlan> SectionResetPlans => Set<SectionResetPlan>();

    private static void ConfigureResetPlans(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SectionResetPlan>(entity =>
        {
            entity.HasOne<Wall>().WithOne().HasForeignKey<SectionResetPlan>(p => p.SectionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>().WithMany().HasForeignKey(p => p.SetById).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(p => p.Day);
        });
    }
}
