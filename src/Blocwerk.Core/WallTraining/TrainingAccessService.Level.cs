// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

/// <content>Who the instance is open to.</content>
public sealed partial class TrainingAccessService
{
    public async Task<TrainingAccessLevel> LevelAsync(CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await gate.AdminAsync(db, ct);
        return await gate.LevelAsync(db, ct);
    }

    public async Task SetLevelAsync(TrainingAccessLevel level, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(level))
        {
            throw new TrainingRefusedException("Choose who Wall Training is open to.");
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var admin = await gate.AdminAsync(db, ct);
        if (await UpdateLevelAsync(db, level, admin.Id, ct))
        {
            return;
        }

        db.TrainingInstanceSettings.Add(new TrainingInstanceSetting { Access = level, SetByUserId = admin.Id, SetAt = clock.GetUtcNow() });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another administrator made the one row a moment earlier: the later choice counts.
            await using var again = await dbContextFactory.CreateDbContextAsync(ct);
            if (!await UpdateLevelAsync(again, level, admin.Id, ct))
            {
                throw;
            }
        }
    }

    private async Task<bool> UpdateLevelAsync(BlocwerkDbContext db, TrainingAccessLevel level, Guid adminId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return await db.TrainingInstanceSettings.ExecuteUpdateAsync(
            s => s.SetProperty(r => r.Access, level).SetProperty(r => r.SetByUserId, adminId).SetProperty(r => r.SetAt, now),
            ct) > 0;
    }
}
