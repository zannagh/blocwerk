// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

public sealed partial class TrainingAccessService
{
    public async Task ReadNoticeAsync(int version, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var owner = await gate.OwnerAsync(db, ct);
        if (!await gate.MayWorkAsync(db, owner, ct))
        {
            throw new UnauthorizedAccessException(owner.IsGuest ? TrainingGate.SignInMessage : TrainingGate.NotEnabledMessage);
        }

        if (version != TrainingNotice.Version)
        {
            throw new TrainingRefusedException("This text has changed. Read the new one first.");
        }

        if (owner.GuestId is { } guestId)
        {
            // Before the first upload there is no row yet: the upload says that the text was accepted.
            var now = clock.GetUtcNow();
            await db.TrainingGuests.Where(g => g.Id == guestId)
                .ExecuteUpdateAsync(s => s.SetProperty(g => g.NoticeVersion, version).SetProperty(g => g.NoticeReadAt, now), ct);
            return;
        }

        var userId = owner.Id;
        if (await UpdateNoticeAsync(db, userId, ct))
        {
            return;
        }

        db.TrainingNoticeReads.Add(new TrainingNoticeRead { UserId = userId, TextVersion = version, ReadAt = clock.GetUtcNow() });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another page or the phone may have answered a moment earlier: that is what was asked for.
            await using var again = await dbContextFactory.CreateDbContextAsync(ct);
            if (!await TrainingGate.HasReadNoticeAsync(again, userId, ct))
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
