// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>Whether a wall's new shape fits; one it replaces counts by the difference.</summary>
internal static class HoldModelRoom
{
    public static async Task EnsureAsync(BlocwerkDbContext db, HoldModelSettings limits, HoldProductModel adding, HoldProductModel? replacing)
    {
        var rows = db.HoldProductModels.IgnoreQueryFilters();
        var more = adding.Bytes - (long)(replacing?.Bytes ?? 0);
        var wall = await rows.Where(m => m.WallId == adding.WallId).SumAsync(m => (long)m.Bytes);
        if (wall + more > limits.MaxBytesPerWall)
        {
            throw new HoldModelFullException(
                $"This wall's 3D shapes would take more than {limits.MaxBytesPerWall / (1024 * 1024)} MB. Remove a 3D shape, then link again.");
        }

        if (await rows.SumAsync(m => (long)m.Bytes) + more > limits.MaxTotalBytes)
        {
            throw new HoldModelFullException("The site takes no more 3D shapes at the moment. Tell an administrator.");
        }
    }
}
