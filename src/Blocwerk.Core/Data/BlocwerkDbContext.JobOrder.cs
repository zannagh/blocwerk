// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>A queued job always has a place in its queue: one saved without it stands where its creation time puts it.</summary>
public partial class BlocwerkDbContext
{
    private void StampJobOrder()
    {
        foreach (var entry in ChangeTracker.Entries<RecognitionJob>().Where(e => e.State == EntityState.Added && e.Entity.SortAt == default))
        {
            entry.Entity.SortAt = entry.Entity.CreatedAt;
        }

        foreach (var entry in ChangeTracker.Entries<GpuJob>().Where(e => e.State == EntityState.Added && e.Entity.SortAt == default))
        {
            entry.Entity.SortAt = entry.Entity.CreatedAt;
        }
    }
}
