// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>The app admin's look-over choices for a demo wall.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<DemoLookOverChoice> DemoLookOverChoices => Set<DemoLookOverChoice>();

    private static void ConfigureDemoLookOver(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DemoLookOverChoice>(entity =>
        {
            entity.HasOne<Wall>().WithMany().HasForeignKey(c => c.DemoWallId).OnDelete(DeleteBehavior.Cascade);

            // One choice per thing shown: saving again replaces it.
            entity.HasIndex(c => new { c.DemoWallId, c.Kind, c.Original }).IsUnique();
        });
    }
}
