// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Blocwerk.Core.Data;

/// <summary>Counts <see cref="Activity.Revision"/> up for every saved change; bulk updates have to do it themselves.</summary>
internal static class ActivityRevision
{
    public static void Apply(ChangeTracker tracker)
    {
        foreach (var entry in tracker.Entries<Activity>().Where(e => e.State == EntityState.Modified).ToList())
        {
            entry.Entity.Revision = entry.Property(a => a.Revision).OriginalValue + 1;
        }
    }
}
