// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Removal;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <summary>Deleting a gym for good, the second step after hiding it.</summary>
public sealed partial class GymService
{
    /// <inheritdoc />
    public async Task<GymRemovalPreview> PreviewDeleteAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, gym, _) = await AsAppAdminAsync(gymId, "Deleting a gym", ct);
        await using var held = db;
        return await GymRemoval.PreviewAsync(db, gym, ct);
    }

    /// <inheritdoc />
    public async Task DeleteAsync(Guid gymId, string typedName, CancellationToken ct = default, bool removeNames = false)
    {
        var (db, gym, admin) = await AsAppAdminAsync(gymId, "Deleting a gym", ct);
        await using var held = db;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeAsync(db, [gymId]);

        // Read again under the lock: shown or deleted meanwhile.
        await db.Entry(gym).ReloadAsync(ct);
        if (gym.RemovedAt is not null)
        {
            throw new InvalidOperationException(NotFoundMessage);
        }

        if (!gym.IsHidden)
        {
            throw new UserFacingException(NotHiddenMessage);
        }

        var name = gym.Name;
        if (!string.Equals(typedName.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new UserFacingException(NameMismatchMessage);
        }

        var (left, clips) = await GymRemoval.RunAsync(db, gym, admin, removeNames, logger, ct);
        await transaction.CommitAsync(ct);
        foreach (var wall in left)
        {
            documents.Drop(wall, Assets.DataDocs.DocumentAudience.Public);
        }

        ClipsOfDeletedBoulders.DeleteFiles(clipStorage, clips, logger);
        logger.LogWarning("Gym {GymId} ({Name}) deleted for good by {AdminId}", gymId, removeNames ? "name removed" : name, admin);
    }
}
