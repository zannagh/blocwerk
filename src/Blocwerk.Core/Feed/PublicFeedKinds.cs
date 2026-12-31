// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;

namespace Blocwerk.Core.Feed;

/// <summary>
/// The feed kinds a reader of a public wall receives, in one place: the changes to what the public documents show (the
/// wall, its panels and segments, its holds and links, its boulders). Everything about people stays out: members,
/// profiles, comments, videos, gallery, activity, ticks, ratings, favourites and counts. A kind added to
/// <see cref="FeedKinds"/> is not delivered to the public until it is listed in <see cref="Listed"/> or
/// <see cref="Withheld"/> (a test fails on an undecided kind).
/// </summary>
public static class PublicFeedKinds
{
    /// <summary>Gets the kinds a public reader receives, as a signal with no actor and no content.</summary>
    public static IReadOnlySet<string> Listed { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        FeedKinds.WallUpdated, FeedKinds.WallManifest, FeedKinds.WallResync, FeedKinds.SegmentChanged, FeedKinds.PanelChanged,
        FeedKinds.LinkChanged, FeedKinds.HoldChanged, FeedKinds.HoldDeleted, FeedKinds.BoulderChanged, FeedKinds.BoulderDeleted,
    };

    /// <summary>Gets the kinds a public reader never receives: people, their content, and what the public documents do not show.</summary>
    public static IReadOnlySet<string> Withheld { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        FeedKinds.MemberChanged, FeedKinds.AccessRevoked, FeedKinds.PanelStaged, FeedKinds.VolumeChanged, FeedKinds.BoulderStats,
        FeedKinds.CommentAdded, FeedKinds.CommentDeleted, FeedKinds.VideoAdded, FeedKinds.VideoStatus, FeedKinds.VideoDeleted,
        FeedKinds.GalleryChanged, FeedKinds.GalleryDeleted, FeedKinds.View3DChanged, FeedKinds.ActivityAdded,
        FeedKinds.ActivityRemoved, FeedKinds.FavoriteChanged, FeedKinds.ProjectChanged, FeedKinds.RatingMine, FeedKinds.TickMine,
        FeedKinds.UserProfile, FeedKinds.TicksResync, FeedKinds.UserResync, FeedKinds.WallsChanged, FeedKinds.DiscussionChanged,
    };

    /// <summary>True when a public reader receives rows of <paramref name="kind"/>. An unknown kind is withheld.</summary>
    /// <param name="kind">The feed kind.</param>
    /// <returns>Whether the kind is on the public allow-list.</returns>
    public static bool Lists(string kind) => Listed.Contains(kind);
}
