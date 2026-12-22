// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <content>What an upload does besides its row: neither may cost a saved clip its file.</content>
public partial class BetaVideoService
{
    // In a gym section the daily limit is counted from the entry: both are saved together, or neither, and the limit is asked
    // again while the person's row is held. On a wall the entry follows on its own (LogUploadAsync).
    private static async Task SaveUploadAsync(BlocwerkDbContext db, Boulder boulder, BetaVideo video)
    {
        await using var held = await SectionLimits.HoldAsync(db, video.UploadedByUserId);
        if (held is null)
        {
            db.BetaVideos.Add(video);
            await db.SaveChangesAsync();
            return;
        }

        await SectionLimits.EnsureRoomAsync(db, video.UploadedByUserId, ActivityType.BetaVideoUploaded);
        db.BetaVideos.Add(video);
        await SectionLimits.SaveAsync(db, held, boulder, video.UploadedByUserId, ActivityType.BetaVideoUploaded);
    }

    // The clip is saved: an entry that cannot be written must not turn the upload into a failed one.
    private async Task LogUploadAsync(Guid wallId, BetaVideo video)
    {
        try
        {
            await activityLogService.LogAsync(wallId, video.BoulderId, ActivityType.BetaVideoUploaded);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Beta video {VideoId} is saved, but its activity entry could not be written", video.Id);
        }
    }

    // After a failed upload. Asks the rows, as a save can fail and still have been committed; when they cannot be asked, the
    // file stays.
    private async Task DropUnnamedAsync(string storedName)
    {
        try
        {
            await using var db = await dbContextFactory.CreateDbContextAsync();
            if (!await db.BetaVideos.IgnoreQueryFilters().AnyAsync(v => v.StoragePath == storedName))
            {
                storage.Delete(storedName);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not look after the file {StoredName} of a failed upload; it may be left behind", storedName);
        }
    }
}
