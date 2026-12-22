// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Asking for a gym: anybody signed in who agreed to the community rules asks, an app admin decides. Only an approval
/// creates the gym. The queue and the decisions are refused to everybody but app admins.
/// </summary>
public interface IGymRequestService
{
    /// <summary>Asks for a gym; the app admins are told.</summary>
    Task<GymRequestView> AskAsync(GymRequestDraft draft, CancellationToken ct = default);

    /// <summary>The caller's own requests, newest first.</summary>
    Task<IReadOnlyList<GymRequestView>> MineAsync(CancellationToken ct = default);

    /// <summary>Takes the caller's own waiting request back.</summary>
    Task WithdrawAsync(Guid requestId, CancellationToken ct = default);

    /// <summary>The waiting requests, oldest first; app admins only.</summary>
    Task<IReadOnlyList<GymRequestView>> WaitingAsync(CancellationToken ct = default);

    /// <summary>How many requests wait; app admins only.</summary>
    Task<int> CountWaitingAsync(CancellationToken ct = default);

    /// <summary>
    /// Creates the gym with the name and address given here and makes the person who asked its owner and an admin; app
    /// admins only. A request is decided once: the second of two decisions is refused.
    /// </summary>
    /// <returns>The new gym.</returns>
    Task<Guid> ApproveAsync(Guid requestId, string? name, string? address, CancellationToken ct = default);

    /// <summary>Declines with a reason, which the person who asked reads; app admins only.</summary>
    Task DeclineAsync(Guid requestId, string? reason, CancellationToken ct = default);
}
