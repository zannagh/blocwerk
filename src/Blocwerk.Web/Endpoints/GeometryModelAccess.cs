// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// Which of a wall's 3D models somebody gets files of, once they may see the wall: the active one, which is what every page
/// shows. A replaced or not yet applied one is for members only, whatever their role on the wall.
/// </summary>
internal static class GeometryModelAccess
{
    /// <summary>Whether the caller, who has passed the wall's gate, gets files of this model.</summary>
    /// <param name="db">A context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="modelId">The model.</param>
    /// <param name="token">The share token of the request; whoever comes with one is no member here.</param>
    /// <param name="currentUser">Who is signed in, or picked on the tablet.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True when its files may be sent.</returns>
    public static async Task<bool> AllowsAsync(
        BlocwerkDbContext db, Guid wallId, Guid modelId, string? token, ICurrentUserService currentUser, CancellationToken ct)
    {
        if (await db.WallGeometryModels.AnyAsync(m => m.Id == modelId && m.WallId == wallId && m.IsActive, ct))
        {
            return true;
        }

        if (!string.IsNullOrEmpty(token))
        {
            return false;
        }

        try
        {
            await currentUser.GetCurrentUserAsync();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
