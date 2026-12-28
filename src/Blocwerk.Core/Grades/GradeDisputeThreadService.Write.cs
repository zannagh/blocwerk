// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Grades;

/// <summary>Writing and removing messages.</summary>
public sealed partial class GradeDisputeThreadService
{
    /// <inheritdoc/>
    public async Task<GradeDisputeThreadMessage> PostAsync(
        Guid boulderId, int lap, string text, Guid? clientRequestId = null, CancellationToken ct = default)
    {
        ClientRequestIds.EnsureValid(clientRequestId);
        text = text?.Trim() ?? string.Empty;
        if (text.Length is 0 or > GradeDiscussionMessage.MaxLength)
        {
            throw new UserFacingException(TextMessage);
        }

        ProhibitedWordList.EnsureAllowed(text);
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await OpenAsync(user, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // With the boulder locked, a message and a decision never pass each other: no message lands in a closed round.
        await GradeVoteQuery.LockBoulderAsync(db, boulderId, ct);
        var boulder = await db.Boulders.AsNoTracking().FirstOrDefaultAsync(b => b.Id == boulderId, ct);
        if (boulder is null || await GradeVoteAccess.OpenAsync(db, boulder, user.Id, ct) is not { MayWrite: true })
        {
            throw new InvalidOperationException("Boulder not found");
        }

        TermsGuard.EnsureAccepted(user, kiosk);
        if (clientRequestId is { } key
            && await db.GradeDiscussionMessages.AsNoTracking().FirstOrDefaultAsync(m => m.UserId == user.Id && m.ClientRequestId == key, ct) is { } replayed)
        {
            return await IsOfBoulderAsync(db, replayed, boulderId, ct)
                ? Posted(replayed, user)
                : throw new ArgumentOutOfRangeException(nameof(clientRequestId), CommentService.ReusedRequestIdMessage);
        }

        var setGrade = LapGrades.GradeFor(boulder.Grade, boulder.LapGrades, lap);
        if (!await IsDisputedAsync(db, boulder, lap, setGrade, ct))
        {
            // Whatever ended the dispute, its discussion ends with it.
            await GradeDisputeThreads.LapseAsync(db, [boulderId], ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            throw new UserFacingException(NotOpenMessage);
        }

        if (!await MayTakePartAsync(db, boulder, lap, user.Id, ct))
        {
            throw new UserFacingException(NotParticipantMessage);
        }

        var since = DateTimeOffset.UtcNow.AddDays(-1);
        if (await db.GradeDiscussionMessages.CountAsync(m => m.UserId == user.Id && m.CreatedAt > since, ct) >= PerDay)
        {
            throw new UserFacingException(LimitMessage);
        }

        var round = await GradeDisputeThreads.OpenAsync(db, boulderId, lap, setGrade, ct);
        var message = new GradeDiscussionMessage { Discussion = round, BoulderId = boulderId, UserId = user.Id, Text = text, ClientRequestId = clientRequestId };
        db.GradeDiscussionMessages.Add(message);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Grade discussion message {MessageId} on boulder {BoulderId}, lap {Lap}, by {UserId}", message.Id, boulderId, lap, user.Id);
        if (push is not null)
        {
            await push.NotifyGradeDiscussionAsync(boulderId, user.Id, lap);
        }

        return Posted(message, user);
    }

    /// <inheritdoc/>
    public async Task DeleteAsync(Guid messageId, CancellationToken ct = default)
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await OpenAsync(user, ct);
        var message = await db.GradeDiscussionMessages.IgnoreQueryFilters()
            .Include(m => m.Discussion).ThenInclude(d => d.Boulder)
            .FirstOrDefaultAsync(m => m.Id == messageId, ct);
        if (message is null || !await ModerationRights.MayRemoveAsync(db, message.Discussion.Boulder.WallId, message.UserId, user.Id, ct))
        {
            logger.LogWarning("Cannot delete grade discussion message {MessageId}: not found for {UserId}", messageId, user.Id);
            throw new InvalidOperationException("Message not found");
        }

        db.GradeDiscussionMessages.Remove(message);
        await db.SaveChangesAsync(ct);
    }

    private static GradeDisputeThreadMessage Posted(GradeDiscussionMessage message, User author) =>
        new(message.Id, author.Id, author.Name, author.HasAvatar, IsDecider: false, message.Text, message.CreatedAt, CanDelete: true);

    private static Task<bool> IsOfBoulderAsync(BlocwerkDbContext db, GradeDiscussionMessage message, Guid boulderId, CancellationToken ct) =>
        db.GradeDiscussions.AnyAsync(d => d.Id == message.DiscussionId && d.BoulderId == boulderId, ct);
}
