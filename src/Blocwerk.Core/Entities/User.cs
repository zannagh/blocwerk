using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

public class User : IEquatable<User>
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(512)]
    public required string Identifier { get; set; }

    [MaxLength(256)]
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// A name the user chose for themselves, overriding the OAuth-provided <see cref="DisplayName"/>.
    /// Null (or empty) means "no custom name set" and the app falls back to <see cref="DisplayName"/>.
    /// Read the effective name through <see cref="Name"/>.
    /// </summary>
    [MaxLength(256)]
    public string? CustomDisplayName { get; set; }

    /// <summary>The user's uploaded avatar image bytes, or null when they have none.</summary>
    public byte[]? AvatarImage { get; set; }

    /// <summary>The content type (e.g. image/jpeg) of <see cref="AvatarImage"/>, or null when none.</summary>
    [MaxLength(64)]
    public string? AvatarContentType { get; set; }

    /// <summary>SHA-256 of <see cref="AvatarImage"/>, kept by <c>ContentHashStamp</c> on every save; null without bytes or before the backfill.</summary>
    public byte[]? AvatarSha256 { get; set; }

    /// <summary>
    /// The user's email address, or null when they have not set one. Stored normalized (trimmed,
    /// lower-cased) and unique (case-insensitively) across users where present. Set only after the
    /// address is confirmed through an email verification code; read the confirmed state via
    /// <see cref="EmailVerified"/>.
    /// </summary>
    [MaxLength(256)]
    public string? Email { get; set; }

    /// <summary>True once the user has confirmed <see cref="Email"/> with a verification code.</summary>
    public bool EmailVerified { get; set; }

    public IdentityRole Role { get; set; } = IdentityRole.User;

    /// <summary>How far ahead the account's jobs go (0 to 5, see <c>JobPriority</c>); null: by role. Only site admins see or set it.</summary>
    public int? JobPriority { get; set; }

    /// <summary>
    /// The username the user chose for password login, or null when they have not set one. Unique
    /// (case-insensitively) across users. Only ever set on an existing OAuth-created user — it is
    /// never a signup path. Read together with <see cref="PasswordHash"/> via <see cref="HasPassword"/>.
    /// </summary>
    [MaxLength(64)]
    public string? LoginUsername { get; set; }

    /// <summary>
    /// The salted KDF hash of the user's login password (produced by IPasswordService), or null when
    /// no password login is configured. Never stores plaintext.
    /// </summary>
    public string? PasswordHash { get; set; }

    /// <summary>
    /// The user's TOTP shared secret (Base32), encrypted at rest with DataProtection, or null when no
    /// authenticator has been enrolled. Never stores the raw secret. Read the on/off state through
    /// <see cref="HasTotp"/> — a non-null secret with <see cref="TotpEnabled"/> still false is a pending
    /// enrolment that has not yet been confirmed with a valid code.
    /// </summary>
    public string? TotpSecretProtected { get; set; }

    /// <summary>
    /// True once the user has confirmed their authenticator with a valid code and TOTP is required on
    /// password login. False both when no secret exists and while an enrolment is still pending.
    /// </summary>
    public bool TotpEnabled { get; set; }

    /// <summary>
    /// The last TOTP time-step this user successfully authenticated with, or null if none yet. A verify
    /// is rejected when its matched step is less than or equal to this value, so a still-valid code can
    /// not be replayed inside its ±1 window.
    /// </summary>
    public long? TotpLastUsedStep { get; set; }

    /// <summary>
    /// Consecutive failed password/TOTP attempts in the current lockout window. Reset to 0 on any
    /// successful password or TOTP authentication. Persisted so the cap survives a cookie re-mint.
    /// </summary>
    public int FailedAuthCount { get; set; }

    /// <summary>
    /// When set and in the future, all password and TOTP attempts for this user are rejected until it
    /// passes (a server-side brute-force lockout). Null when the account is not locked.
    /// </summary>
    public DateTimeOffset? LockoutUntil { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// When the person behind this account erased it, or null for a live account. A deleted account
    /// is NOT removed from the table: every personal column above is scrubbed and the row stays
    /// behind as a tombstone so the content the person contributed to shared walls (boulders, setter
    /// credits, comments, ascents) keeps rendering — credited to
    /// <see cref="Helpers.PlaceholderIdentity.DisplayName"/>. The timestamp is the audit record that
    /// a deletion happened; it retains none of what was deleted.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// When an app admin suspended this account, or null for an account in good standing. A suspended account cannot
    /// sign in by any route, and its open sessions, device keys and API keys stop working until it is unsuspended.
    /// </summary>
    public DateTimeOffset? SuspendedAt { get; set; }

    /// <summary>
    /// When the person last signed out everywhere, or null. A browser session that began at or before this moment, or that
    /// does not say when it began, is over. Linked apps and API keys are not browser sessions and are not touched.
    /// </summary>
    public DateTimeOffset? SessionsEndedAt { get; set; }

    /// <summary>
    /// What last happened to the second factor that the owner should hear about, or null. A mail tells it where there is a
    /// confirmed address; everybody else reads it here for a while, whoever is signed in.
    /// </summary>
    public SecondFactorEvent? SecondFactorEvent { get; set; }

    /// <summary>When <see cref="SecondFactorEvent"/> happened.</summary>
    public DateTimeOffset? SecondFactorEventAt { get; set; }

    /// <summary>
    /// When this account agreed to the community rules (<c>/terms</c>): ticked at sign-up, or the one-time notice an
    /// older account sees. Null until then; nothing is refused while it is null.
    /// </summary>
    public DateTimeOffset? TermsAcceptedAt { get; set; }

    /// <summary>
    /// Up to when this person knows which of their walls are public, from the notice about it; null when they never closed
    /// one. The notice comes back when a wall of theirs is made public after that. What visitors may read is decided by
    /// <see cref="PublicWallNoticeFirstSeenAt"/>.
    /// </summary>
    public DateTimeOffset? PublicWallNoticeSeenAt { get; set; }

    /// <summary>
    /// When this person first closed the notice, by the server's clock: visitors of a public wall read only comments written
    /// after it, unless the person shares their info. Null shows none. Closing the notice again never moves it; only going
    /// back from <see cref="HiddenOnPublicWalls"/> to a made-up name does, to that moment.
    /// </summary>
    public DateTimeOffset? PublicWallNoticeFirstSeenAt { get; set; }

    public int ProgressionWindowDays { get; set; } = 60;

    public ProgressionGroupBy ProgressionGroupBy { get; set; } = ProgressionGroupBy.Week;

    /// <summary>
    /// The wall this user considers their home wall, or null if none is set. Points at a wall the
    /// user is a member of; cleared (set to null) if that wall is deleted.
    /// </summary>
    public Guid? HomeWallId { get; set; }

    /// <summary>The gym Home opens instead of a wall. Never set together with <see cref="HomeWallId"/>.</summary>
    public Guid? HomeGymId { get; set; }

    /// <summary>
    /// The user's preferred bouldering grade scale. True (the default) seeds grade inputs with the
    /// Fontainebleau scale; false seeds them with the V-Scale. Only a UI default — a boulder's grade
    /// is still stored as a free string and can be entered on either scale.
    /// </summary>
    public bool PreferFontGrades { get; set; } = true;

    /// <summary>
    /// Whether the person reads grades on their usual scale in gyms with grades of their own; off, the default, they read the
    /// gym's. Only what is shown: points never change with it.
    /// </summary>
    public bool PrefersUsualScaleInGyms { get; set; }

    /// <summary>
    /// The person's time zone ("Europe/Berlin") as their browser or phone last reported it, or null when none did; read
    /// through <see cref="Blocwerk.Core.Helpers.PersonDay"/>, where null is UTC. It hints at where somebody is, so it is
    /// shown to the person only.
    /// </summary>
    [MaxLength(Helpers.PersonDay.MaxZoneIdLength)]
    public string? TimeZoneId { get; set; }

    /// <summary>
    /// The account's own switch "allow sharing my info on public walls", off until the person turns it on. On, a visitor
    /// of a public wall may see the name, picture, videos and leaderboard place; off, the person stays unnamed there.
    /// Read through <see cref="Blocwerk.Core.Public.PublicSharingConsent"/>, never on its own: a hidden or erased account
    /// is never shared, whatever this says.
    /// </summary>
    public bool SharesInfoOnPublicWalls { get; set; }

    /// <summary>
    /// Whether <see cref="SharesInfoOnPublicWalls"/> was ever on. Visitors have read the person's comments and climbs under
    /// their real name then, so a made-up name on the same rows would tell whose it is: whoever shared once and does not
    /// now is not shown to visitors at all. Goes with the account when it is erased.
    /// </summary>
    public bool SharedInfoBefore { get; set; }

    /// <summary>
    /// The person's own answer that visitors of public walls see nothing of them, not even under a made-up name. Off until they
    /// pick it. Never on together with <see cref="SharesInfoOnPublicWalls"/>, and stronger should both be on. Read through
    /// <see cref="Blocwerk.Core.Public.PublicSharingConsent"/>.
    /// </summary>
    public bool HiddenOnPublicWalls { get; set; }

    /// <summary>
    /// The account's own switch "allow sharing my info in gyms", off until the person turns it on: whether everybody who is signed
    /// in reads the name with the person's comments and clips in a gym's sections. Apart from
    /// <see cref="SharesInfoOnPublicWalls"/>, so that a yes to public walls is never taken for one to gyms. Read through
    /// <see cref="Blocwerk.Core.Gyms.GymSharingConsent"/>, never on its own.
    /// </summary>
    public bool SharesInfoInGyms { get; set; }

    /// <summary>
    /// Whether <see cref="SharesInfoInGyms"/> was ever on: what <see cref="SharedInfoBefore"/> is for public walls. Goes with the
    /// account when it is erased.
    /// </summary>
    public bool SharedInfoInGymsBefore { get; set; }

    /// <summary>
    /// What <see cref="HiddenOnPublicWalls"/> is for public walls: the person's answer that a gym's sections show nothing of
    /// them. Read through <see cref="Blocwerk.Core.Gyms.GymSharingConsent"/>.
    /// </summary>
    public bool HiddenInGyms { get; set; }

    /// <summary>
    /// The notification types this user has opted OUT of, stored as a <see cref="NotificationType"/>
    /// bitmask. <see cref="NotificationType.None"/> (0, the default) means every type is on, so any
    /// type added later is on-by-default for existing users. A set bit means that type is disabled.
    /// </summary>
    public NotificationType DisabledNotifications { get; set; } = NotificationType.None;

    /// <summary>
    /// The OAuth provider identities linked to this user. A user is born from one OAuth login and may
    /// later own several (account linking). Legacy users and dev logins may have none until their next
    /// login attaches one lazily.
    /// </summary>
    public ICollection<UserIdentity> Identities { get; set; } = [];

    public ICollection<WallMember> WallMemberships { get; set; } = [];

    public ICollection<Attempt> Attempts { get; set; } = [];

    public ICollection<HangboardSession> HangboardSessions { get; set; } = [];

    public ICollection<PullupSession> PullupSessions { get; set; } = [];

    /// <summary>The user's active Web Push subscriptions, one per device/browser.</summary>
    public ICollection<PushSubscription> PushSubscriptions { get; set; } = [];

    /// <summary>
    /// The effective display name: the user-chosen <see cref="CustomDisplayName"/> when set,
    /// otherwise the OAuth-provided <see cref="DisplayName"/> fallback.
    /// </summary>
    public string Name => string.IsNullOrWhiteSpace(CustomDisplayName) ? DisplayName : CustomDisplayName;

    /// <summary>
    /// When the climber opted in to keeping workout times and ratings from Apple Health on this server; null when not.
    /// </summary>
    public DateTimeOffset? HealthSyncSince { get; set; }

    /// <summary>
    /// When the climber said that ratings from Apple Health may count in their effort statistics, a yes of its own beside
    /// <see cref="HealthSyncSince"/>; null when not, and gone with that one.
    /// </summary>
    public DateTimeOffset? HealthRatingsCountSince { get; set; }

    /// <summary>True when this row is a deletion tombstone rather than a live account.</summary>
    public bool IsDeleted => DeletedAt is not null;

    /// <summary>True while an app admin has this account suspended (<see cref="SuspendedAt"/>).</summary>
    public bool IsSuspended => SuspendedAt is not null;

    /// <summary>True when the user has an avatar image stored (drives the avatar rendering path).</summary>
    public bool HasAvatar => AvatarImage is { Length: > 0 };

    /// <summary>True when the user has configured a login username + password (drives the profile UI state).</summary>
    public bool HasPassword => !string.IsNullOrEmpty(PasswordHash);

    /// <summary>True when TOTP two-factor is enabled on this account (drives the profile UI + login challenge).</summary>
    public bool HasTotp => TotpEnabled;

    /// <summary>
    /// Set on a loaded row when this account is hidden from the context's viewer (<see cref="Access.HiddenAccountList"/>),
    /// so a byline credits nobody (<see cref="Services.BoulderSetterNames.Describe"/>). Never stored.
    /// </summary>
    [NotMapped]
    public bool IsHiddenFromViewer { get; set; }

    public string UserName => Identifier.Split("__").FirstOrDefault() ?? Identifier;

    public string UserAuthId => Identifier.Split("__").LastOrDefault() ?? Identifier;

    public bool Equals(User? other) => other is not null && GetType() == other.GetType() && Id == other.Id;

    public override bool Equals(object? obj) => obj is User other && Equals(other);

    public override int GetHashCode() => Id.GetHashCode();
}
