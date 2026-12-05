// <copyright file="UpdateDiagnosticsReader.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Refresh.Diagnostics;

/// <summary>
/// Hands a wall admin the diagnostics file of one of the wall's update runs (<see cref="UpdateDiagnosticsSettings"/>).
/// Null when diagnostics are off, the run is another wall's, or no file was written for it.
/// </summary>
public sealed class UpdateDiagnosticsReader(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUser,
    UpdateDiagnosticsSettings settings)
{
    /// <summary>The file's bytes (JSON), or null.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="refreshId">The run.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The bytes, or null.</returns>
    /// <exception cref="UnauthorizedAccessException">The user is not an admin of the wall.</exception>
    public async Task<byte[]?> ReadAsync(Guid wallId, Guid refreshId, CancellationToken ct)
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, ct);
        if (!settings.Enabled || !await db.WallRefreshes.AnyAsync(r => r.Id == refreshId && r.WallId == wallId, ct))
        {
            return null;
        }

        var path = settings.FileOf(refreshId);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, ct) : null;
    }
}
