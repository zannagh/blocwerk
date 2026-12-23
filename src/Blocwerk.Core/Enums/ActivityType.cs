namespace Blocwerk.Core.Enums;

public enum ActivityType
{
    HoldAdded = 0,
    HoldMoved = 1,
    HoldDeleted = 2,
    HoldColorChanged = 3,
    HoldShapeChanged = 4,
    HoldNamed = 5,
    BoulderCreated = 10,
    BoulderArchived = 11,
    BoulderRevised = 12,
    BoulderPublished = 13,
    WallReset = 20,
    WallPhotoUploaded = 21,
    WallPhotoStaged = 22,
    WallPhotoConfirmed = 23,
    WallPhotoDiscarded = 24,
    WallRecreated = 25,

    /// <summary>An admin removed an earlier photo for good; the entry does not say which, or why.</summary>
    WallPhotoRemoved = 26,
    HoldMarkedModified = 6,
    HoldMerged = 7,
    MemberJoined = 30,
    MemberRoleChanged = 31,

    /// <summary>An admin removed a member; the entry's author is the admin, its subject the person removed.</summary>
    MemberRemoved = 32,

    /// <summary>A member left the wall; the entry's author is the person who left.</summary>
    MemberLeft = 33,

    /// <summary>The owner made the wall public: anyone may read it without an account.</summary>
    WallMadePublic = 34,

    /// <summary>The owner made a public wall private again.</summary>
    WallMadePrivate = 35,

    /// <summary>The owner showed the leaderboard to visitors of the public wall.</summary>
    VisitorLeaderboardShown = 36,

    /// <summary>The owner hid the leaderboard from visitors again.</summary>
    VisitorLeaderboardHidden = 37,
    AttemptLogged = 40,
    CommentAdded = 50,

    /// <summary>An admin removed somebody else's comment; the entry's author is the admin, and it does not say whose it was.</summary>
    CommentRemoved = 51,
    BetaVideoUploaded = 60,

    /// <summary>An admin removed somebody else's beta video; the entry's author is the admin, and it does not say whose it was.</summary>
    BetaVideoRemoved = 61,
}
