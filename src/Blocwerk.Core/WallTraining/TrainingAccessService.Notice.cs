// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

public sealed partial class TrainingAccessService
{
    public bool OpenToEverybody => gate.OpenToEverybody;

    public async Task ReadNoticeAsync(int version, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.OwnerAsync(db);
        if (!await gate.IsEnabledAsync(db, user.Id, ct))
        {
            throw new UnauthorizedAccessException(TrainingGate.NotEnabledMessage);
        }

        if (version != TrainingNotice.Version)
        {
            throw new TrainingRefusedException("This text has changed. Read the new one first.");
        }

        if (await UpdateNoticeAsync(db, user.Id, ct))
        {
            return;
        }

        db.TrainingNoticeReads.Add(new TrainingNoticeRead { UserId = user.Id, TextVersion = version, ReadAt = clock.GetUtcNow() });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another page or the phone may have answered a moment earlier: that is what was asked for.
            await using var again = await dbContextFactory.CreateDbContextAsync(ct);
            if (!await TrainingGate.HasReadNoticeAsync(again, user.Id, ct))
            {
                throw;
            }
        }
    }

    // True when the person has a row. One that names this version already keeps its time: that is when they first read it.
    private async Task<bool> UpdateNoticeAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return await TrainingGate.HasReadNoticeAsync(db, userId, ct)
            || await db.TrainingNoticeReads.Where(n => n.UserId == userId).ExecuteUpdateAsync(
                s => s.SetProperty(n => n.TextVersion, TrainingNotice.Version).SetProperty(n => n.ReadAt, now),
                ct) > 0;
    }
}
