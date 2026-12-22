// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// The <see cref="AccountSessionState"/> of accounts, kept in memory for a short time: every request and every click on
/// an open page asks for it.
/// </summary>
public interface IAccountSessionStates
{
    /// <summary>The account's state, or null when there is no such account; that answer is never remembered.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The state, or null.</returns>
    Task<AccountSessionState?> OfAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Forgets the account's state. Call it after the change is committed: before, another request could read and keep the old one.</summary>
    /// <param name="userId">The account.</param>
    void Forget(Guid userId);
}
