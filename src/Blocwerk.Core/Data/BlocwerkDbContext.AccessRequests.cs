// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>Model configuration of <see cref="WallAccessRequest"/>. Strictly additive.</summary>
public partial class BlocwerkDbContext
{
    public DbSet<WallAccessRequest> WallAccessRequests => Set<WallAccessRequest>();

    private static void ConfigureAccessRequests(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WallAccessRequest>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Note).HasMaxLength(WallAccessRequest.NoteMaxLength);
            entity.Property(r => r.ShownName).HasMaxLength(WallAccessRequest.ShownNameMaxLength);
            entity.HasOne(r => r.Wall).WithMany().HasForeignKey(r => r.WallId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);

            // One open request per account and wall, held by the database, not only by the service's check.
            entity.HasIndex(r => new { r.WallId, r.UserId }).IsUnique().HasFilter("\"Status\" = 0")
                .HasDatabaseName("IX_WallAccessRequests_OnePendingPerAccountAndWall");
            entity.HasIndex(r => new { r.UserId, r.CreatedAt });
            entity.HasIndex(r => new { r.WallId, r.Status });
        });
    }
}
