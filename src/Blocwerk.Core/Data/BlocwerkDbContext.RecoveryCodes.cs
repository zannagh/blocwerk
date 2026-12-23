// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>The codes that stand in for a lost authenticator.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<RecoveryCode> RecoveryCodes => Set<RecoveryCode>();

    private static void ConfigureRecoveryCode(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RecoveryCode>(entity =>
        {
            entity.HasOne(c => c.User)
                .WithMany()
                .HasForeignKey(c => c.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(c => new { c.UserId, c.CodeHash }).IsUnique();
        });
    }
}
