// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>The shared hold products and their manufacturers.</summary>
public partial class BlocwerkDbContext
{
    private const string NotMerged = "\"MergedIntoId\" IS NULL";

    public DbSet<HoldManufacturer> HoldManufacturers => Set<HoldManufacturer>();

    public DbSet<HoldProduct> HoldProducts => Set<HoldProduct>();

    private static void ConfigureHoldProducts(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<HoldManufacturer>(entity =>
        {
            entity.HasOne<User>().WithMany().HasForeignKey(m => m.CreatedByUserId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<HoldManufacturer>().WithMany().HasForeignKey(m => m.MergedIntoId).OnDelete(DeleteBehavior.Restrict);

            // Two people typing the same new name at once cannot make two of it.
            entity.HasIndex(m => m.MatchKey).IsUnique().HasFilter(NotMerged);
        });

        modelBuilder.Entity<HoldProduct>(entity =>
        {
            entity.HasOne<HoldManufacturer>().WithMany().HasForeignKey(p => p.ManufacturerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(p => p.CreatedByUserId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<HoldProduct>().WithMany().HasForeignKey(p => p.MergedIntoId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(p => new { p.ManufacturerId, p.MatchKey }).IsUnique().HasFilter(NotMerged);

            // Whether an edit goes live or becomes a proposal is decided from the approval read before the save: a save
            // made on an approval that changed meanwhile (an admin approved it) must not land, so it is re-decided.
            entity.Property(p => p.Approval).IsConcurrencyToken();
        });

        modelBuilder.Entity<Hold>()
            .HasOne<HoldProduct>().WithMany().HasForeignKey(h => h.HoldProductId).OnDelete(DeleteBehavior.Restrict);
    }
}
