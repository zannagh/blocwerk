// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Web.State;

/// <summary>
/// The <see cref="ICurrentUserService"/> a background re-detect plan hands its service: the editor who asked for it, as
/// the request had them. So the plan runs the same wall-editor check as in the request, after the request is gone (the
/// capture pipeline's <c>CaptureActingUser</c> does the same). Only the read members are supported.
/// </summary>
internal sealed class RedetectActingUser(User user) : ICurrentUserService
{
    public Task<User> GetCurrentUserAsync() => Task.FromResult(user);

    public Task<User?> GetUserByIdAsync(Guid id) => Task.FromResult<User?>(user.Id == id ? user : null);

    public Task<IReadOnlyList<string>> GetLinkedProvidersAsync() => Task.FromResult<IReadOnlyList<string>>([]);

    public void InvalidateCache()
    {
        // Fixed user for the lifetime of one plan; nothing is cached.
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

    private static NotSupportedException NotSupported() => new("A re-detect plan never edits an account.");
}
