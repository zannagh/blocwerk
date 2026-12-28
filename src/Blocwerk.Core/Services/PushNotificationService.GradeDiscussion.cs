// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>The notice of a new message in a grade discussion.</summary>
public sealed partial class PushNotificationService
{
    /// <summary>At most one notice per author and boulder in this time: a conversation does not ring the phone with every line.</summary>
    internal static readonly TimeSpan DiscussionNoticeWindow = TimeSpan.FromMinutes(10);

    private readonly AscentNoticeMemory discussions = new(TimeProvider.System, DiscussionNoticeWindow);

    /// <inheritdoc/>
    public Task NotifyGradeDiscussionAsync(Guid boulderId, Guid actorId, int lap = 1) =>
        GuardAsync(nameof(NotifyGradeDiscussionAsync), async db =>
        {
            var boulder = await db.Boulders.Where(b => b.Id == boulderId).Select(b => new { b.Name, b.WallId }).FirstOrDefaultAsync();
            if (boulder is null || await IsHiddenAsync(db, actorId))
            {
                return;
            }

            var recipients = await GradeDiscussionRecipientsAsync(db, boulder.WallId, boulderId, lap, actorId);
            if (recipients.Count == 0 || !discussions.TryClaim(boulderId, actorId))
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

    /// <summary>
    /// Those who take part in the round that is open now: the people who decide, the people whose vote counts in it, and
    /// those who wrote in it, without the author and without anybody who may not read the boulder any more (taken off the
    /// wall, barred from the gym, a gym that is hidden) or who blocked the author.
    /// </summary>
    /// <param name="db">Any context.</param>
    /// <param name="wallId">The boulder's wall or section.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="lap">The graded number of laps.</param>
    /// <param name="actorId">The author of the message.</param>
    /// <returns>Their ids.</returns>
    internal static async Task<List<Guid>> GradeDiscussionRecipientsAsync(Data.BlocwerkDbContext db, Guid wallId, Guid boulderId, int lap, Guid actorId)
    {
        var section = await IsSectionAsync(db, wallId);
        var deciders = await GradeProposalRecipientsAsync(db, wallId, boulderId, actorId, pastBlocks: section);
        var voters = (await GradeVoteQuery.CountedAsync(db, [boulderId])).Where(v => v.Lap == lap && v.IsOpen).Select(v => v.UserId);
        var writers = await db.GradeDiscussionMessages.IgnoreQueryFilters()
            .Where(m => m.BoulderId == boulderId && m.Discussion.Lap == lap && m.Discussion.ResolvedAt == null)
            .Select(m => m.UserId).Distinct().ToListAsync();
        var blockers = section ? [] : await db.UserBlocks.Where(b => b.BlockedId == actorId).Select(b => b.BlockerId).ToListAsync();
        var gymId = section ? await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.GymId).FirstOrDefaultAsync() : null;

        var candidates = deciders.Union(voters).Union(writers).Where(id => id != actorId && !GhostUser.Is(id) && !blockers.Contains(id));
        var recipients = new List<Guid>();
        foreach (var id in candidates)
        {
            var mayRead = gymId is { } gym
                ? await GymClimberAccess.MayReadAsync(db, gym, id)
                : await GradeDeciders.BelongsAsync(db, wallId, id);
            if (mayRead)
            {
                recipients.Add(id);
            }
        }

        return recipients;
    }
}
