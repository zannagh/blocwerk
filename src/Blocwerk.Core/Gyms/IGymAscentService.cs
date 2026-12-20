// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Logging by grade in a gym (<see cref="GymAscent"/>). A person's climbs are theirs: every call reads and changes the
/// caller's own rows only, and refuses a caller who is not signed in or is suspended with
/// <see cref="UnauthorizedAccessException"/>.
/// </summary>
public interface IGymAscentService
{
    /// <summary>
    /// Logs a climb of <paramref name="grade"/> (Font or V; stored as Font) in a gym that is not hidden, else "Gym not
    /// found". The same <paramref name="clientRequestId"/> again answers the climb it made.
    /// </summary>
    Task<GymAscent> LogAsync(
        Guid gymId, string? grade, AttemptType type, DateTimeOffset? loggedAt = null, Guid? clientRequestId = null, CancellationToken ct = default);

    /// <summary>One page of the caller's climbs in the gym, newest first; also while the gym is hidden.</summary>
    Task<GymAscentPage> ListMineAsync(Guid gymId, int page, int limit, CancellationToken ct = default);

    /// <summary>Deletes one of the caller's climbs in the gym; false when it is not theirs or not there.</summary>
    Task<bool> DeleteMineAsync(Guid gymId, Guid ascentId, CancellationToken ct = default);
}
