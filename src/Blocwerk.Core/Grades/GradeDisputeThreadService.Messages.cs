// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Grades;

/// <summary>Reading the messages: who is shown, and under which name.</summary>
public sealed partial class GradeDisputeThreadService
{
    // The rounds right before this one that lapsed (a vote taken back, a voter gone) on the same grade: they stand for the
    // same dispute, so the round shows them above its own. A round that somebody decided on stops the chain and stays history.
    // Read only; nothing is stored for it.
    private static async Task<List<Guid>> EarlierRoundsAsync(BlocwerkDbContext db, Guid boulderId, int lap, GradeDiscussion round, CancellationToken ct)
    {
        var before = await db.GradeDiscussions.AsNoTracking()
            .Where(d => d.BoulderId == boulderId && d.Lap == lap && d.ResolvedAt != null && d.Id != round.Id && d.ResolvedAt <= round.OpenedAt)
            .OrderByDescending(d => d.ResolvedAt)
            .Select(d => new { d.Id, d.SetGrade, d.ResolvedGrade, d.Decided })
            .ToListAsync(ct);
        return [.. before
            .TakeWhile(d => !d.Decided && CountedGradeVote.SameGrade(d.SetGrade, round.SetGrade) && CountedGradeVote.SameGrade(d.ResolvedGrade, round.SetGrade))
            .Select(d => d.Id)];
    }

    private async Task<List<GradeDisputeThreadMessage>> MessagesAsync(
        BlocwerkDbContext db,
        Boulder boulder,
        IReadOnlyCollection<Guid> disputeIds,
        IReadOnlyCollection<Guid> earlierIds,
        User reader,
        CancellationToken ct)
    {
        var rows = db.GradeDiscussionMessages.AsNoTracking();
        var section = db.OpenSectionId is null ? null : await names.MeetAsync(db, boulder.Id, reader.Id, ct);
        if (section is not null)
        {
            // Who is left out is the cast's to say, blocks included: a made-up name that is missing would tell whose it is.
            rows = rows.IgnoreQueryFilters([BlocwerkDbContext.BlockedFilter]).Where(m => section.Authors.Contains(m.UserId));
        }

        var found = await rows.Include(m => m.User).Where(m => disputeIds.Contains(m.DiscussionId)).OrderBy(m => m.CreatedAt).ToListAsync(ct);
        var deciders = await GradeDeciders.SettersAsync(db, boulder.Id);

        // Whether the reader may take down what others wrote: an admin of the wall, or a moderator. Asked once, about nobody in particular.
        var moderates = await ModerationRights.MayRemoveAsync(db, boulder.WallId, Guid.NewGuid(), reader.Id, ct);
        return found.ConvertAll(m =>
        {
            var (authorId, name, avatar, text, own) = (m.UserId, m.User.Name, m.User.HasAvatar, m.Text, m.UserId == reader.Id);
            if (section is not null && !own && !GhostUser.Is(m.UserId))
            {
                // The section's own rule for a comment, applied to a stand-in: the same names, the same cleaning.
                var stand = new BoulderComment { UserId = m.UserId, User = m.User, Text = m.Text };
                section.Show(stand);
                (authorId, name, avatar, text) = (stand.UserId, stand.User.Name, false, stand.Text);
            }

            return new GradeDisputeThreadMessage(m.Id, authorId, name, avatar, deciders.Contains(m.UserId), text, m.CreatedAt, own || moderates, earlierIds.Contains(m.DiscussionId));
        });
    }
}
