// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Feed;

/// <summary>
/// The feed of a gym's section. Who reads it is <see cref="GymClimberAccess"/>'s answer, and which of its rows reach them is
/// decided here: only what an open boulder page shows, and nothing of a draft to anybody but its author and the gym's people.
/// </summary>
public static class FeedSectionReaders
{
    // The rows a climber gets: about a boulder page. Members, activity, videos and the rest stay out.
    private static readonly string[] Listed =
    [
        FeedKinds.CommentAdded, FeedKinds.CommentDeleted, FeedKinds.DiscussionChanged, FeedKinds.BoulderStats,
        FeedKinds.BoulderChanged, FeedKinds.BoulderDeleted, FeedKinds.WallResync,
    ];

    // Of those, the kinds whose Members rows are not about drafts: a discussion's, and an archived boulder's comments.
    private static readonly string[] AlsoFromMembers =
        [FeedKinds.CommentAdded, FeedKinds.CommentDeleted, FeedKinds.DiscussionChanged];

    /// <summary>The viewer of a person in the section <paramref name="wallId"/>, or null when it is none or they may not read it.</summary>
    public static async Task<FeedViewer?> ForUserAsync(
        BlocwerkDbContext db, Guid wallId, Guid userId, CancellationToken cancellationToken = default)
    {
        if (!await GymClimberAccess.OpenAsync(db, wallId, userId, SectionAccess.Read, cancellationToken))
        {
            return null;
        }

        var gymId = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.GymId).FirstAsync(cancellationToken);
        return FeedViewer.Section(userId, await GymClimberAccess.RunsGymAsync(db, gymId!.Value, userId, cancellationToken));
    }

    /// <summary>The kinds a section reader may get from the rows of <paramref name="audience"/>.</summary>
    internal static string[] KindsOf(FeedViewer viewer, FeedAudience audience) => audience switch
    {
        FeedAudience.Wall => Listed,
        FeedAudience.Members => viewer.RunsGym ? Listed : AlsoFromMembers,
        _ => [],
    };

    internal static bool Allows(FeedViewer viewer, WallChange row) => KindsOf(viewer, row.Audience).Contains(row.Kind);

    /// <summary>
    /// False for a row of a draft or a taken-down boulder going to a section reader who may not see it now, and where the
    /// boulder's state was not read (the reader subscribed during the read).
    /// </summary>
    internal static bool AllowsNow(FeedViewer viewer, WallChange row, FeedHydrated hydrated) =>
        !viewer.IsSectionReader || viewer.RunsGym
        || row.Kind is FeedKinds.BoulderChanged or FeedKinds.BoulderDeleted
        || row.BoulderId is not { } boulderId
        || (hydrated.CommentBoulders.TryGetValue(boulderId, out var state)
            && (!(state.IsDraft || state.IsTakenDown) || state.CreatedByUserId == viewer.UserId));
}
