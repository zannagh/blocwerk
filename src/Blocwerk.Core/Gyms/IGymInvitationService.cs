// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// The one way to become a maintainer of somebody's gym: an admin makes a link and passes it on, and the person who
/// opens it accepts. Nobody has a role in a gym they did not agree to. (An app admin's handover is the exception: it
/// follows a request of the new owner.) A link works once, for <see cref="GymService.InvitationLifetime"/>, and only
/// while its maker is still an admin of the gym and the gym is not hidden.
/// </summary>
public interface IGymInvitationService
{
    /// <summary>Makes an invitation; the gym's admins only.</summary>
    Task<GymInvitationCreated> InviteAsync(Guid gymId, GymRole role, CancellationToken ct = default);

    /// <summary>The unanswered invitations whose link still works in time; the gym's admins only.</summary>
    Task<IReadOnlyList<GymInvitationView>> InvitationsAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>Takes an invitation back; the gym's admins only. One that is gone already is fine.</summary>
    Task WithdrawInvitationAsync(Guid gymId, Guid invitationId, CancellationToken ct = default);

    /// <summary>What a link offers the signed-in reader, or null when it does not work (any more).</summary>
    Task<GymInvitationOffer?> InvitationAsync(string token, CancellationToken ct = default);

    /// <summary>Accepts: the caller gets the role and the link is used up. Returns the gym.</summary>
    Task<Guid> AcceptInvitationAsync(string token, CancellationToken ct = default);
}
