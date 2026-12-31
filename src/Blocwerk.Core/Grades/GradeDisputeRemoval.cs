// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Grades;

/// <summary>A moderator's removal of a reported message, past the guard of a section, with its feed row.</summary>
internal static class GradeDisputeRemoval
{
    public static Task<int> RemoveAsync(BlocwerkDbContext db, Guid messageId, ILogger logger, CancellationToken ct)
    {
        var message = db.GradeDiscussionMessages.IgnoreQueryFilters().Where(m => m.Id == messageId);
        return FeedBulkWrite.RunAsync(
            db,
            "grade discussion message removal",
            () => message.Select(m => new { m.BoulderId, m.Discussion.Boulder.WallId }).ToListAsync(ct),
            () => message.ExecuteDeleteAsync(ct),
            (found, _) => found.Select(m => new WallChange
            {
                WallId = m.WallId,
                BoulderId = m.BoulderId,
                Kind = FeedKinds.DiscussionChanged,
                EntityId = messageId,
                Audience = FeedAudience.Members,
                SchemaVersion = FeedSchema.PayloadVersion,
            }),
            logger,
            ct);
    }
}
