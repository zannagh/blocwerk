// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>An account's job priority, for site admins only (see <c>JobPriority</c>).</summary>
public interface IAccountPriorityService
{
    /// <summary>What is stored for the account and what counts for it; null without such an account.</summary>
    Task<AccountPriority?> GetAsync(Guid userId);

    /// <summary>Sets the priority (0 to 5), or with null goes back to the default of the account's role.</summary>
    Task SetAsync(Guid userId, int? priority);
}
