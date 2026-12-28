// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Asking to maintain a gym that exists: anybody signed in who agreed to the community rules asks, an app admin decides.
/// The queue and the decisions are refused to everybody but app admins.
/// </summary>
public interface IGymClaimService
{
    /// <summary>Claims a gym; the app admins are told.</summary>
    Task<GymClaimView> ClaimAsync(GymClaimDraft draft, CancellationToken ct = default);

    /// <summary>The caller's own claims, newest first.</summary>
    Task<IReadOnlyList<GymClaimView>> MineAsync(CancellationToken ct = default);

    /// <summary>Takes the caller's own waiting claim back.</summary>
    Task WithdrawAsync(Guid claimId, CancellationToken ct = default);

    /// <summary>The waiting claims, oldest first; app admins only.</summary>
    Task<IReadOnlyList<GymClaimView>> WaitingAsync(CancellationToken ct = default);

    /// <summary>How many claims wait; app admins only.</summary>
    Task<int> CountWaitingAsync(CancellationToken ct = default);

    /// <summary>Approves a claim as <paramref name="how"/> says; app admins only. A claim is decided once.</summary>
    Task ApproveAsync(Guid claimId, GymClaimApproval how = GymClaimApproval.AddAdmin, CancellationToken ct = default);

    /// <summary>Declines with a reason, which the person who asked reads; app admins only.</summary>
    Task DeclineAsync(Guid claimId, string? reason, CancellationToken ct = default);
}
