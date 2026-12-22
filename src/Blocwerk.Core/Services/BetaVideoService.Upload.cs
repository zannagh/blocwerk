// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <content>What an upload does besides its row: neither may cost a saved clip its file.</content>
public partial class BetaVideoService
{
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
