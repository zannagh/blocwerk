// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Logging by grade, in a gym or in none (<see cref="GymAscent"/>). A person's climbs are theirs: every call reads and
/// changes the caller's own rows only, and refuses a caller who is not signed in or is suspended with
/// <see cref="UnauthorizedAccessException"/>.
/// </summary>
public interface IGymAscentService
{
    /// <summary>
    /// Logs a climb of <paramref name="grade"/> (Font or V; stored as Font) in a gym that is not hidden, else "Gym not
    /// found", or with no gym given as one climbed in no gym. The same <paramref name="clientRequestId"/> again answers
    /// the climb it made. A time more than five minutes ahead is refused. With <paramref name="sessionId"/>, one of the
    /// caller's ended sessions in the same place ("Session not found" otherwise), it is a climb of that session: logged
    /// at its start unless a time inside it is given, and part of its activity.
    /// </summary>
    Task<GymAscent> LogAsync(
        Guid? gymId, string? grade, AttemptType type, DateTimeOffset? loggedAt = null, Guid? clientRequestId = null, Guid? sessionId = null, CancellationToken ct = default);

    /// <summary>
    /// One page of the caller's climbs, newest first: those in the gym (also while it is hidden), or with no gym given
    /// all of them, those of a deleted gym and those logged without a gym included.
    /// </summary>
    Task<GymAscentPage> ListMineAsync(Guid? gymId, int page, int limit, CancellationToken ct = default);

    /// <summary>One page of the caller's climbs logged without a gym, newest first; never those of a deleted gym.</summary>
    Task<GymAscentPage> ListWithoutGymAsync(int page, int limit, CancellationToken ct = default);

    /// <summary>Deletes one of the caller's climbs, in the gym when one is given; false when it is not theirs or not there.</summary>
    Task<bool> DeleteMineAsync(Guid? gymId, Guid ascentId, CancellationToken ct = default);

    /// <summary>Deletes one of the caller's climbs logged without a gym; false when it is not theirs or was logged in a gym.</summary>
    Task<bool> DeleteWithoutGymAsync(Guid ascentId, CancellationToken ct = default);
}
