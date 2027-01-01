// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public.AccessRequests;

/// <summary>
/// Request Access: a signed-in person who is not a member asks to join a public wall, and the wall's admins decide. Every call
/// answers <see cref="AccessRequestsUnavailableException"/> while the instance switch for public walls is off.
/// </summary>
public interface IWallAccessRequestService
{
    /// <summary>The caller's own standing with the wall.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The phase; never anything about the wall's people.</returns>
    /// <exception cref="UnauthorizedAccessException">Nobody is signed in.</exception>
    /// <exception cref="AccessRequestsUnavailableException">The wall is not public now, or the switch is off.</exception>
    Task<AccessRequestState> MyStateAsync(Guid wallId, CancellationToken ct = default);

    /// <summary>Asks to join. A second ask while one waits changes nothing and answers <see cref="AccessRequestPhase.Pending"/>.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="note">An optional note to the admins, at most 280 characters, through the word filter.</param>
    /// <param name="shownName">An optional name to show the admins when the account does not share its info, at most 40 characters.</param>
    /// <param name="ct">Cancellation.</param>
    /// <param name="showsAccount">
    /// The client told the person that the admins see their account's name and e-mail address; <paramref name="shownName"/> is then ignored.
    /// </param>
    /// <returns>The phase after the call.</returns>
    /// <exception cref="UnauthorizedAccessException">Nobody is signed in.</exception>
    /// <exception cref="AccessRequestsUnavailableException">The wall is not public now, is the demo, or the switch is off.</exception>
    /// <exception cref="AccessRequestLimitException">The account asked for five new requests in the last day.</exception>
    /// <exception cref="Services.UserFacingException">The note or name is too long or holds a prohibited word.</exception>
    Task<AccessRequestState> RequestAsync(Guid wallId, string? note, string? shownName, bool showsAccount = false, CancellationToken ct = default);

    /// <summary>The wall's pending requests, oldest first. Wall admins and the owner only.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The requests.</returns>
    /// <exception cref="UnauthorizedAccessException">The caller is a member who is not an admin.</exception>
    /// <exception cref="AccessRequestsUnavailableException">The caller is not on the wall, or the switch is off.</exception>
    Task<IReadOnlyList<AccessRequestItem>> PendingAsync(Guid wallId, CancellationToken ct = default);

    /// <summary>Decides a pending request, once. Wall admins and the owner only.</summary>
    /// <param name="wallId">The wall the request is for.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="action">The decision.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when the decision is saved.</returns>
    /// <exception cref="UnauthorizedAccessException">The caller is a member who is not an admin.</exception>
    /// <exception cref="AccessRequestsUnavailableException">The caller is not on the wall, or the switch is off.</exception>
    /// <exception cref="Services.UserFacingException">The request is gone or was decided already.</exception>
    Task DecideAsync(Guid wallId, Guid requestId, AccessRequestAction action, CancellationToken ct = default);

    /// <summary>The accounts that may not ask this wall again, last blocked first. Wall admins and the owner only.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The blocked accounts.</returns>
    /// <exception cref="UnauthorizedAccessException">The caller is a member who is not an admin.</exception>
    /// <exception cref="AccessRequestsUnavailableException">The caller is not on the wall, or the switch is off.</exception>
    Task<IReadOnlyList<BlockedRequesterItem>> BlockedAsync(Guid wallId, CancellationToken ct = default);

    /// <summary>
    /// Takes a block back, so the account may ask again at once. Wall admins and the owner only. A request that is not blocked
    /// (any more) is left as it is. An account blocked more than once on the wall is freed of every block there.
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="requestId">The blocked request.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when the block is gone.</returns>
    /// <exception cref="UnauthorizedAccessException">The caller is a member who is not an admin.</exception>
    /// <exception cref="AccessRequestsUnavailableException">The caller is not on the wall, or the switch is off.</exception>
    Task UnblockAsync(Guid wallId, Guid requestId, CancellationToken ct = default);
}
