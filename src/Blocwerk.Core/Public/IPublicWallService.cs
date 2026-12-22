// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>
/// The per-wall "public" flag: whether anyone may read the wall without an account. Only the wall's owner changes it
/// (not another admin), only while the instance switch is on, and never for the demo wall.
/// </summary>
public interface IPublicWallService
{
    /// <summary>
    /// What the setting shows to the caller; hidden for anybody but the owner, and while the switch is off unless the wall
    /// is still flagged (then the owner can make it private).
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The state; never throws for a caller who may not see the setting.</returns>
    Task<PublicWallState> StateAsync(Guid wallId, CancellationToken ct = default);

    /// <summary>Makes the wall public, after the owner confirmed every point of <paramref name="confirmed"/>.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="confirmed">The checklist as the owner ticked it.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True when this call made it public; false when it was public already.</returns>
    /// <exception cref="UnauthorizedAccessException">The caller is not the wall's owner.</exception>
    /// <exception cref="Services.UserFacingException">The switch is off, the wall is the demo or the checklist is incomplete.</exception>
    Task<bool> MakePublicAsync(Guid wallId, PublicWallChecklist confirmed, CancellationToken ct = default);

    /// <summary>
    /// Makes the wall private again, at once: the next read without a grant is refused and no public document stays in
    /// memory. Works with the instance switch off too, as it only takes access away.
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True when this call made it private; false when it was private already. Never returns with the wall still public.</returns>
    /// <exception cref="UnauthorizedAccessException">The caller is not the wall's owner.</exception>
    Task<bool> MakePrivateAsync(Guid wallId, CancellationToken ct = default);

    /// <summary>
    /// Shows the leaderboard to visitors of the public wall, or hides it from them. Off until the owner switches it on,
    /// and off again once the wall is made private.
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="shown">Whether visitors see it.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True when this call changed it.</returns>
    /// <exception cref="UnauthorizedAccessException">The caller is not the wall's owner.</exception>
    /// <exception cref="Services.UserFacingException">Asked to show it on a wall that is not public by its owner's choice.</exception>
    Task<bool> ShowLeaderboardAsync(Guid wallId, bool shown, CancellationToken ct = default);
}
