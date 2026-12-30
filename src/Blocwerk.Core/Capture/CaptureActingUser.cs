using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Capture;

/// <summary>
/// The <see cref="ICurrentUserService"/> the capture pipeline hands to the wall services it calls:
/// the admin who started the capture. So the background import goes through exactly the same
/// wall-admin check as the UI would — a user who lost admin rights since cannot activate a model.
/// Only the read members are supported; the pipeline never edits an account.
/// </summary>
internal sealed class CaptureActingUser(User user) : ICurrentUserService
{
    public Task<User> GetCurrentUserAsync() => Task.FromResult(user);

    public Task<User?> GetUserByIdAsync(Guid id) => Task.FromResult<User?>(user.Id == id ? user : null);

    public Task<IReadOnlyList<string>> GetLinkedProvidersAsync() => Task.FromResult<IReadOnlyList<string>>([]);

    public void InvalidateCache()
    {
        // Fixed user for the lifetime of one pipeline step; nothing is cached.
    }

    public Task SetHomeWallAsync(Guid? wallId) => throw NotSupported();

    public Task SetHomeGymAsync(Guid? gymId) => throw NotSupported();

    public Task SetPreferFontGradesAsync(bool preferFont) => throw NotSupported();

    public Task SetPrefersUsualScaleInGymsAsync(bool prefers) => throw NotSupported();

    public Task SetTimeZoneAsync(string zoneId) => throw NotSupported();

    public Task SetSharesInfoOnPublicWallsAsync(bool shares) => throw NotSupported();

    public Task SetSharesInfoInGymsAsync(bool shares) => throw NotSupported();

    public Task SetShownOnPublicWallsAsync(ShownAs answer) => throw NotSupported();

    public Task SetShownInGymsAsync(ShownAs answer) => throw NotSupported();

    public Task SetNotificationDisabledAsync(NotificationType type, bool disabled) => throw NotSupported();

    public Task SetDisplayNameAsync(string? name) => throw NotSupported();

    public Task SetAvatarAsync(byte[]? image, string? contentType) => throw NotSupported();

    public Task<TotpEnrollment> BeginTotpEnrollmentAsync(string? currentPassword) => throw NotSupported();

    public Task<IReadOnlyList<string>?> ConfirmTotpAsync(string code) => throw NotSupported();

    public Task<bool> DisableTotpAsync(string code, string? password = null) => throw NotSupported();

    private static NotSupportedException NotSupported() => new("The capture pipeline never edits an account.");
}
