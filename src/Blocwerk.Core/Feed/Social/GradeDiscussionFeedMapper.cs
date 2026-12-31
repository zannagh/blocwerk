// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Blocwerk.Core.Feed.Social;

/// <summary>
/// <c>discussion.changed</c>: a grade discussion's message or round changed. For the wall's members only, as the discussion
/// is. A new message is credited to its author, so hidden accounts and blocks keep it back like a comment
/// (<see cref="FeedHiddenAccounts"/>, <see cref="FeedBlocks"/>); every other change names nobody.
/// </summary>
internal sealed class GradeDiscussionFeedMapper : IFeedMapper
{
    public IReadOnlyCollection<Type> EntityTypes { get; } = [typeof(GradeDiscussion), typeof(GradeDiscussionMessage)];

    public void Map(EntityEntry entry, FeedMapContext context)
    {
        var (boulderId, id) = entry.Entity is GradeDiscussionMessage m
            ? (m.BoulderId, m.Id)
            : (((GradeDiscussion)entry.Entity).BoulderId, ((GradeDiscussion)entry.Entity).Id);
        var row = SocialRows.OnBoulder(boulderId, FeedKinds.DiscussionChanged, id, payload: null);
        row.Audience = FeedAudience.Members;
        if (entry.State == EntityState.Added && entry.Entity is GradeDiscussionMessage written)
        {
            row.ActorUserId = written.UserId;
            context.Add(row);
        }
        else
        {
            context.AddWithoutActor(row);
        }
    }
}
