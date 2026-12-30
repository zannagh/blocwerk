namespace Blocwerk.Core.Enums;

/// <summary>
/// The kinds of push notification the app can send. Stored per-user as an OPT-OUT bitmask on
/// <see cref="Entities.User.DisabledNotifications"/>: a set bit means the user has turned that type
/// OFF. A zero mask (the default) therefore means every type is on, and any type added here later is
/// on-by-default for existing users without a data migration.
/// </summary>
[Flags]
public enum NotificationType
{
    /// <summary>No type. Used as the "nothing opted out" default value of the stored mask.</summary>
    None = 0,

    /// <summary>Someone started a session on a wall you are a member of.</summary>
    SessionStarted = 1,

    /// <summary>The app is back online after an update (sent only after a real maintenance window).</summary>
    AppOnline = 2,

    /// <summary>A boulder was published to a wall you are a member of.</summary>
    BoulderAdded = 4,

    /// <summary>Someone commented on a boulder you set.</summary>
    CommentOnYourBoulder = 8,

    /// <summary>Someone sent or flashed a boulder you set.</summary>
    SendOnYourBoulder = 16,

    /// <summary>Someone added a beta video to a boulder you set.</summary>
    BetaOnYourBoulder = 32,

    /// <summary>Someone joined a wall you are a member of.</summary>
    MemberJoined = 64,

    /// <summary>A wall's 3D model is ready (a capture you started), or ready to confirm (a first scan's proposed model).</summary>
    WallModelReady = 128,

    /// <summary>A wall update (new panel photos or a scan) is ready to review: to the wall's owner and admins.</summary>
    WallUpdateReady = 256,

    /// <summary>Someone reported content on a wall you administer (or anywhere, for an app admin).</summary>
    ContentReported = 1024,

    /// <summary>People asked to join a public wall you administer (one notice an hour, with no names).</summary>
    AccessRequested = 2048,

    /// <summary>Someone would give a boulder you set another grade.</summary>
    GradeVoteOnYourBoulder = 4096,

    /// <summary>Your request for a gym was answered; for an app admin also: somebody asked for a gym.</summary>
    GymRequests = 8192,

    /// <summary>Somebody wrote in the discussion of a grade you voted on or decide on.</summary>
    GradeDiscussion = 16384,

    /// <summary>The setting plan of a gym you are an admin of resets a section tomorrow.</summary>
    SettingPlan = 32768,
}
