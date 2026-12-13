// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// An app admin's suspension of an account (<see cref="Entities.User.SuspendedAt"/>). While suspended, the account
/// cannot sign in by any route (OAuth, password, Apple, device link), its open sessions end on their next request, its
/// device and API keys authenticate as nobody, and the jobs its 3D runners had claimed go back to the queue.
/// Unsuspending restores the account; nothing is deleted.
/// </summary>
public interface IUserSuspensionService
{
    /// <summary>Suspends <paramref name="userId"/>; suspending a suspended account changes nothing.</summary>
    /// <exception cref="UnauthorizedAccessException">The caller is not an administrator of the installation.</exception>
    /// <exception cref="UserFacingException">The caller's own account, or another administrator's.</exception>
    /// <exception cref="InvalidOperationException">"User not found": no live account with that id.</exception>
    Task SuspendAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Lifts the suspension of <paramref name="userId"/>; an account that is not suspended stays as it is.</summary>
    /// <exception cref="UnauthorizedAccessException">The caller is not an administrator of the installation.</exception>
    /// <exception cref="InvalidOperationException">"User not found": no live account with that id.</exception>
    Task UnsuspendAsync(Guid userId, CancellationToken ct = default);
}
