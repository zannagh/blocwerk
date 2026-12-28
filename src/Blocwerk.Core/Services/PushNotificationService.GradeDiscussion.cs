// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>The notice of a new message in a grade discussion.</summary>
public sealed partial class PushNotificationService
{
    /// <inheritdoc/>
    public Task NotifyGradeDiscussionAsync(Guid boulderId, Guid actorId, int lap = 1) =>
        GuardAsync(nameof(NotifyGradeDiscussionAsync), async db =>
        {
            var boulder = await db.Boulders.Where(b => b.Id == boulderId).Select(b => new { b.Name, b.WallId }).FirstOrDefaultAsync();
            if (boulder is null || await IsHiddenAsync(db, actorId))
            {
                return;
            }

            // Those who decide, and everybody who said what they think of the grade or wrote in this round, but not the author.
            var recipients = await GradeProposalRecipientsAsync(db, boulder.WallId, boulderId, actorId, pastBlocks: await IsSectionAsync(db, boulder.WallId));
            var voters = await db.GradeVotes.IgnoreQueryFilters()
                .Where(v => v.BoulderId == boulderId && v.Lap == lap && v.UserId != actorId && v.User.DeletedAt == null)
                .Select(v => v.UserId)
                .ToListAsync();
            var blockers = await db.UserBlocks.Where(b => b.BlockedId == actorId).Select(b => b.BlockerId).ToListAsync();
            recipients = [.. recipients.Union(voters.Where(id => !blockers.Contains(id)))];
            if (recipients.Count == 0)
            {
                return;
            }

            var payload = new PushPayload(
                Title: boulder.Name,
                Body: lap == 1 ? $"New message about the grade of {boulder.Name}." : $"New message about the grade of {lap} laps of {boulder.Name}.",
                Url: await BoulderUrlAsync(db, boulder.WallId, boulderId),
                Tag: $"grade-talk-{boulderId}");

            await SendToUsersAsync(recipients, payload, NotificationType.GradeDiscussion);
        });
}
