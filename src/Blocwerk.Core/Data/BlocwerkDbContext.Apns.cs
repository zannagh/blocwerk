// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>Model configuration of the companion app's Apple push tokens (<see cref="ApnsDevice"/>). Strictly additive.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<ApnsDevice> ApnsDevices => Set<ApnsDevice>();

    /// <remarks>
    /// Hangs off its user and off the device key that registered it, gone with either. One row per key and one per
    /// token (both unique); the user index serves the recipient fan-out.
    /// </remarks>
    private static void ConfigureApns(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ApnsDevice>(entity =>
        {
            entity.HasIndex(d => d.ApiKeyId).IsUnique();
            entity.HasIndex(d => d.Token).IsUnique();
            entity.HasIndex(d => d.UserId);

            entity.HasOne(d => d.User)
                .WithMany()
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(d => d.ApiKey)
                .WithMany()
                .HasForeignKey(d => d.ApiKeyId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
