// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Feed;

/// <summary>
/// Whom a subscription delivers to: the audiences the viewer belongs to on the wall, and the signed-in user (for
/// <see cref="FeedAudience.User"/> rows, which go to their own user only). Access to the wall itself is checked by the
/// caller before it subscribes. A viewer may also read some kinds of <see cref="FeedAudience.Members"/> rows without being a
/// member (<see cref="MemberKinds"/>): those rows are narrowed again at delivery (<see cref="FeedKioskActivity"/>), so their
/// stored audience never has to widen.
/// </summary>
public sealed class FeedViewer
{
    // The members rows a kiosk tablet reads, narrowed at delivery (FeedKioskActivity).
    private static readonly string[] KioskKinds = [FeedKinds.ActivityAdded, FeedKinds.ActivityRemoved];

    public FeedViewer(
        IEnumerable<FeedAudience> audiences, Guid? userId, IEnumerable<string>? memberKinds = null, bool isRestingKiosk = false)
    {
        Audiences = audiences.Where(a => a != FeedAudience.User).ToHashSet();
        UserId = userId;
        MemberKinds = Audiences.Contains(FeedAudience.Members) ? new HashSet<string>() : (memberKinds ?? []).ToHashSet();
        IsRestingKiosk = isRestingKiosk && !Audiences.Contains(FeedAudience.Members);
    }

    /// <summary>Gets the shared audiences (<see cref="FeedAudience.User"/> is decided by <see cref="UserId"/>).</summary>
    public IReadOnlySet<FeedAudience> Audiences { get; }

    public Guid? UserId { get; }

    /// <summary>
    /// Gets the kinds of <see cref="FeedAudience.Members"/> rows this viewer reads although it is no member, each still
    /// subject to the delivery-time rule of <see cref="FeedKioskActivity"/>. Empty for a member, who reads them all anyway.
    /// </summary>
    public IReadOnlySet<string> MemberKinds { get; }

    /// <summary>
    /// Gets a value indicating whether this is a kiosk tablet with nobody picked, whose bylines name consenting members
    /// only (<c>KioskBylines</c>, applied by <see cref="AuthorVisibility"/>).
    /// </summary>
    public bool IsRestingKiosk { get; }

    /// <summary>
    /// Gets a value indicating whether this is a reader of a public wall with no other grant on it. It receives only the
    /// kinds of <see cref="PublicFeedKinds"/>, as signals: no actor, no payload, no content (<see cref="AuthorVisibility"/>).
    /// </summary>
    public bool IsPublicReader { get; private init; }

    /// <summary>
    /// Gets a value indicating whether this reads a gym's section. Its rows are signals, like a public reader's: names there
    /// are made up per reader and boulder, so what changed is read again through the pages' own rules
    /// (<see cref="FeedSectionReaders"/>).
    /// </summary>
    public bool IsSectionReader { get; private init; }

    /// <summary>Gets a value indicating whether a section reader is one of the gym's people, who see drafts.</summary>
    public bool RunsGym { get; private init; }

    /// <summary>Gets a value indicating whether this viewer's envelopes name nobody and carry no content.</summary>
    public bool IsSignalOnly => IsPublicReader || IsSectionReader;

    /// <summary>Whoever may read a gym's section.</summary>
    public static FeedViewer Section(Guid userId, bool runsGym) =>
        new([FeedAudience.Wall], userId) { IsSectionReader = true, RunsGym = runsGym };

    /// <summary>A reader of a public wall: the wall audience, narrowed to the public kinds, and never a user id.</summary>
    public static FeedViewer Public() => new([FeedAudience.Wall], null) { IsPublicReader = true };

    /// <summary>A share-link or anonymous kiosk viewer.</summary>
    public static FeedViewer Anonymous() => new([FeedAudience.Wall], null);

    /// <summary>
    /// A kiosk tablet bound to the wall with nobody picked. It reads the wall's activity (<c>activity.added</c> and
    /// <c>activity.removed</c>, members rows) as far as <see cref="FeedKioskActivity"/> lets it, which a share link does
    /// not, and names consenting members only (<see cref="IsRestingKiosk"/>).
    /// </summary>
    public static FeedViewer Kiosk() => new([FeedAudience.Wall], null, KioskKinds, isRestingKiosk: true);

    /// <summary>
    /// A kiosk tablet acting as a member: <see cref="Kiosk"/>'s rows, with the bylines that member reads elsewhere. It never
    /// carries the acting member's id: the tablet is shared, so a member's own rows (<c>tick.mine</c>, <c>rating.mine</c>,
    /// <c>favorite.changed</c>) must not reach it.
    /// </summary>
    public static FeedViewer KioskActing() => new([FeedAudience.Wall], null, KioskKinds);

    /// <summary>A member of the wall.</summary>
    public static FeedViewer Member(Guid userId) => new([FeedAudience.Wall, FeedAudience.Members], userId);

    /// <summary>A setter or admin of the wall (sees drafts).</summary>
    public static FeedViewer Setter(Guid userId) => new([FeedAudience.Wall, FeedAudience.Members, FeedAudience.Setters], userId);

    /// <summary>True when <paramref name="row"/> may reach this viewer.</summary>
    public bool Allows(WallChange row) => IsSectionReader
        ? FeedSectionReaders.Allows(this, row)
        : row.Audience == FeedAudience.User
        ? UserId is { } user && row.AudienceUserId == user
        : Audiences.Contains(row.Audience) && (!IsPublicReader || PublicFeedKinds.Lists(row.Kind));
}
