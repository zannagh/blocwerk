// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Linq.Expressions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Feed;

/// <summary>
/// Which rows a read returns. The caller has already checked that the viewer may read the wall; the filter only narrows
/// the rows to the audiences the viewer belongs to. <see cref="FeedAudience.User"/> rows go to their own user only.
/// </summary>
public sealed class FeedFilter
{
    private FeedFilter(Expression<Func<WallChange, bool>> predicate)
    {
        Predicate = predicate;
    }

    /// <summary>Gets the row predicate (translates to SQL on both providers).</summary>
    public Expression<Func<WallChange, bool>> Predicate { get; }

    /// <summary>One wall's rows for the given audiences, plus that wall's <see cref="FeedAudience.User"/> rows of <paramref name="viewerUserId"/>.</summary>
    public static FeedFilter ForWall(Guid wallId, IReadOnlyCollection<FeedAudience> audiences, Guid? viewerUserId)
    {
        var shared = audiences.Where(a => a != FeedAudience.User).ToArray();
        return new FeedFilter(c => c.WallId == wallId
            && (shared.Contains(c.Audience) || (c.Audience == FeedAudience.User && viewerUserId != null && c.AudienceUserId == viewerUserId)));
    }

    /// <summary>
    /// One wall's rows for <paramref name="viewer"/>: <see cref="ForWall"/>, plus the <see cref="FeedAudience.Members"/> rows
    /// of the kinds it reads without being a member (<see cref="FeedViewer.MemberKinds"/>). Those still have to pass
    /// <see cref="FeedKioskActivity"/> before they leave the server.
    /// </summary>
    public static FeedFilter ForViewer(Guid wallId, FeedViewer viewer)
    {
        var shared = viewer.Audiences.ToArray();
        var kinds = viewer.MemberKinds.ToArray();
        var userId = viewer.UserId;
        if (viewer.IsPublicReader)
        {
            // The public reader: wall rows of the listed kinds only, whatever else the row's audience would allow.
            var listed = PublicFeedKinds.Listed.ToArray();
            return new FeedFilter(c => c.WallId == wallId && c.Audience == FeedAudience.Wall && listed.Contains(c.Kind));
        }

        if (viewer.IsSectionReader)
        {
            var open = FeedSectionReaders.KindsOf(viewer, FeedAudience.Wall);
            var members = FeedSectionReaders.KindsOf(viewer, FeedAudience.Members);
            return new FeedFilter(c => c.WallId == wallId
                && ((c.Audience == FeedAudience.Wall && open.Contains(c.Kind))
                    || (c.Audience == FeedAudience.Members && members.Contains(c.Kind))));
        }

        return new FeedFilter(c => c.WallId == wallId
            && (shared.Contains(c.Audience)
                || (c.Audience == FeedAudience.User && userId != null && c.AudienceUserId == userId)
                || (c.Audience == FeedAudience.Members && kinds.Contains(c.Kind))));
    }

    /// <summary>
    /// Every row of one wall, whatever its audience: the hub's own read, which narrows the rows per subscriber
    /// (<see cref="FeedViewer.Allows"/>) before anything leaves the server. Never hand its rows to a client unfiltered.
    /// </summary>
    public static FeedFilter AllOfWall(Guid wallId) => new(c => c.WallId == wallId);

    /// <summary>One user's own rows across every wall (favourites, own ticks, profile).</summary>
    public static FeedFilter ForUser(Guid userId) =>
        new(c => c.Audience == FeedAudience.User && c.AudienceUserId == userId);
}
