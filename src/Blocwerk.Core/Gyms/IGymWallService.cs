// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Takes a wall out of its gym: an admin of the gym at any time, or the wall's owner (also while the gym is hidden or
/// public walls are switched off) while their account allows one more wall of their own (app admins have no limit).
/// It is a private home wall again, with its members and everything logged on it,
/// and the gym's people have no rights on it any more unless they are its members.
/// </summary>
public interface IGymWallService
{
    /// <summary>The gym of the wall, for who may take the wall out; null for everybody else, a home wall and a kiosk tablet.</summary>
    Task<GymWallState?> StateAsync(Guid wallId, CancellationToken ct = default);

    /// <summary>Takes the wall out of its gym. A wall in no gym stays as it is.</summary>
    /// <exception cref="UnauthorizedAccessException">The caller neither owns the wall nor is an admin of its gym, or is suspended.</exception>
    /// <exception cref="Services.UserFacingException">The caller owns the wall and has no room for one more of their own.</exception>
    Task TakeOutAsync(Guid wallId, CancellationToken ct = default);
}
