using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Abstractions;

public interface ICurrentUserService
{
    Task<User> GetCurrentUserAsync();

    /// <summary>
    /// Looks up a user by id without any current-user context. Returns null when no such user
    /// exists. Used to render another member's public profile fields (display name, role, join date);
    /// callers are responsible for enforcing whether the viewer may see that profile.
    /// </summary>
    Task<User?> GetUserByIdAsync(Guid id);

    /// <summary>
    /// Returns the OAuth provider keys ("github"/"google"/"microsoft") currently linked to the signed-in
    /// user, drawn from their <see cref="UserIdentity"/> rows. Drives the profile's "linked accounts"
    /// list and decides which "Link {provider}" buttons to offer.
    /// </summary>
    Task<IReadOnlyList<string>> GetLinkedProvidersAsync();

    /// <summary>
    /// Drops the per-scope cached user so the next <see cref="GetCurrentUserAsync"/> re-reads from
    /// the database. Call after mutating the current user's own row (e.g. settings changes) so a
    /// follow-up read in the same circuit sees the new values.
    /// </summary>
    void InvalidateCache();

    /// <summary>
    /// Sets (or clears, when <paramref name="wallId"/> is null) the current user's home wall and
    /// invalidates the cached user. When a wall id is given, the current user must be a member of
    /// that wall or the wall must be public now; otherwise an <see cref="InvalidOperationException"/> is thrown and nothing changes.
    /// </summary>
    Task SetHomeWallAsync(Guid? wallId);

    /// <summary>
    /// As <see cref="SetHomeWallAsync"/> for a gym: it must not be hidden, or the current user helps run it, else a
    /// <see cref="GymNotVisibleException"/> is thrown. Setting a gym or a wall clears the other; null leaves the other alone.
    /// </summary>
    Task SetHomeGymAsync(Guid? gymId);

    /// <summary>
    /// Sets the current user's preferred grade scale: true seeds grade inputs with the Fontainebleau
    /// scale, false with the V-Scale. Persisted on the user row and read back via
    /// <see cref="Entities.User.PreferFontGrades"/>. Invalidates the cached user.
    /// </summary>
    Task SetPreferFontGradesAsync(bool preferFont);

    /// <summary>
    /// Sets what the current user is shown in gyms with grades of their own: true their usual scale, false the gym's grades
    /// (<see cref="Entities.User.PrefersUsualScaleInGyms"/>). Invalidates the cached user.
    /// </summary>
    Task SetPrefersUsualScaleInGymsAsync(bool prefers);

    /// <summary>
    /// Turns the current user's "allow sharing my info on public walls" on or off
    /// (<see cref="Entities.User.SharesInfoOnPublicWalls"/>). On ends "nothing"
    /// (<see cref="Entities.User.HiddenOnPublicWalls"/>), off leaves it as it is. Invalidates the cached user.
    /// </summary>
    /// <param name="shares">True to allow it.</param>
    /// <returns>A task that completes when the setting is saved.</returns>
    Task SetSharesInfoOnPublicWallsAsync(bool shares);

    /// <summary>
    /// Turns the current user's "allow sharing my info in gyms" on or off (<see cref="Entities.User.SharesInfoInGyms"/>).
    /// On ends "nothing" (<see cref="Entities.User.HiddenInGyms"/>), off leaves it as it is. Invalidates the cached user.
    /// </summary>
    /// <param name="shares">True to allow it.</param>
    /// <returns>A task that completes when the setting is saved.</returns>
    Task SetSharesInfoInGymsAsync(bool shares);

    /// <summary>
    /// Stores the current user's answer to what visitors of public walls see of them. Invalidates the cached user.
    /// </summary>
    /// <param name="answer">Nothing, a made-up name, or their name.</param>
    /// <returns>A task that completes when the answer is saved.</returns>
    /// <exception cref="MadeUpNameRefusedException">A made-up name, where their real one was shown before.</exception>
    Task SetShownOnPublicWallsAsync(ShownAs answer);

    /// <summary>The same for the sections of gyms (<see cref="SetShownOnPublicWallsAsync"/>); neither answer stands for the other.</summary>
    /// <param name="answer">Nothing, a made-up name, or their name.</param>
    /// <returns>A task that completes when the answer is saved.</returns>
    /// <exception cref="MadeUpNameRefusedException">A made-up name, where their real one was shown before.</exception>
    Task SetShownInGymsAsync(ShownAs answer);

    /// <summary>
    /// Stores the time zone the current user's own browser or phone reports (<see cref="Entities.User.TimeZoneId"/>).
    /// Writes and invalidates the cached user only when it differs from the stored one.
    /// </summary>
    /// <param name="zoneId">A zone name such as "Europe/Berlin".</param>
    /// <returns>A task that completes when the zone is saved.</returns>
    /// <exception cref="ArgumentException">The name is unknown; nothing changes.</exception>
    Task SetTimeZoneAsync(string zoneId);

    /// <summary>
    /// Enables or disables a single notification type for the current user. The stored value is an
    /// opt-OUT bitmask (<see cref="Entities.User.DisabledNotifications"/>): <paramref name="disabled"/>
    /// true sets the type's bit (opts out), false clears it (opts back in). Invalidates the cached user.
    /// </summary>
    Task SetNotificationDisabledAsync(NotificationType type, bool disabled);

    /// <summary>
    /// Sets the current user's chosen display name. A null/whitespace value clears it, so the UI
    /// falls back to the OAuth-provided name. The value is trimmed and capped at 256 characters.
    /// Invalidates the cached user.
    /// </summary>
    Task SetDisplayNameAsync(string? name);

    /// <summary>
    /// Sets (or clears, when <paramref name="image"/> is null) the current user's avatar image.
    /// The content type must be jpeg, png or webp and the image at most ~4 MB; otherwise an
    /// <see cref="InvalidOperationException"/> is thrown and nothing changes. Invalidates the
    /// cached user.
    /// </summary>
    Task SetAvatarAsync(byte[]? image, string? contentType);

    /// <summary>
    /// Begins TOTP enrolment for the signed-in user: generates a fresh secret, persists it in its
    /// encrypted form on the user (leaving <see cref="Entities.User.TotpEnabled"/> false — enrolment is
    /// pending until a code is confirmed), and returns the secret, provisioning URI and QR to display
    /// once. Asks for the password (<paramref name="currentPassword"/>): whoever switches it on decides who can sign in
    /// with that password afterwards. The user must already have one; otherwise an
    /// <see cref="InvalidOperationException"/> is thrown. Invalidates the cached user.
    /// </summary>
    Task<TotpEnrollment> BeginTotpEnrollmentAsync(string? currentPassword);

    /// <summary>
    /// Confirms a pending TOTP enrolment by verifying <paramref name="code"/> against the stored
    /// (decrypted) secret. On success sets <see cref="Entities.User.TotpEnabled"/> to true and returns
    /// the ten recovery codes, to be shown this once; on an invalid code returns null and leaves the enrolment
    /// pending. Invalidates the cached user on success.
    /// </summary>
    Task<IReadOnlyList<string>?> ConfirmTotpAsync(string code);

    /// <summary>
    /// Disables TOTP for the signed-in user after verifying <paramref name="code"/> against their current
    /// authenticator (step-up re-auth), or as one of their recovery codes together with <paramref name="password"/>: clears
    /// the stored secret and the recovery codes and sets <see cref="Entities.User.TotpEnabled"/> to false, then returns
    /// true. Returns false and changes nothing when the code or the password is wrong or TOTP is not enabled. A code that
    /// was used before, or that cannot be one, throws a <see cref="Services.UserFacingException"/> and is no wrong try.
    /// Invalidates the cached user on success.
    /// </summary>
    Task<bool> DisableTotpAsync(string code, string? password = null);
}
