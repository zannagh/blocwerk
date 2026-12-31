// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Allowances;

/// <summary>
/// A person's home walls and asking for one more: anybody signed in asks, one request open at a time, an app admin
/// decides. The queue and the decisions are refused to everybody but app admins; a kiosk or visitor session can do none
/// of it.
/// </summary>
public interface IWallAllowanceService
{
    /// <summary>What the caller has, may have, and last asked.</summary>
    Task<WallAllowance> MineAsync(CancellationToken ct = default);

    /// <summary>Asks for one more home wall; only at the limit. The app admins are told.</summary>
    Task<WallRequestView> AskAsync(string? reason, CancellationToken ct = default);

    /// <summary>The waiting requests, oldest first; app admins only.</summary>
    Task<IReadOnlyList<WallRequestView>> WaitingAsync(CancellationToken ct = default);

    /// <summary>How many requests wait; app admins only.</summary>
    Task<int> CountWaitingAsync(CancellationToken ct = default);

    /// <summary>One waiting request with the person's walls, or null when it waits no more; app admins only.</summary>
    Task<WallRequestDetail?> DetailAsync(Guid requestId, CancellationToken ct = default);

    /// <summary>Allows the person one more home wall than they have or may have; app admins only, once per request.</summary>
    Task ApproveAsync(Guid requestId, CancellationToken ct = default);

    /// <summary>Declines with a reason, which the person who asked reads; app admins only.</summary>
    Task DeclineAsync(Guid requestId, string? reason, CancellationToken ct = default);
}
