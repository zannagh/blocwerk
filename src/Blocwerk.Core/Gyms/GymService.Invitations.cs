// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Visits;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <summary>Invitations to help run a gym.</summary>
public sealed partial class GymService
{
    /// <summary>How many unanswered invitations a gym has at most.</summary>
    public const int OpenInvitations = 10;

    /// <summary>The answer for a link that never worked, was used, was taken back, ran out, or is not for this person.</summary>
    public const string InvitationGoneMessage = "This invitation doesn't work any more. Ask for a new one.";

    /// <summary>The refusal past <see cref="OpenInvitations"/>.</summary>
    public const string InvitationLimitMessage = "There are 10 open invitations already. Take one back first.";

    /// <summary>The refusal of somebody who has nothing to gain from the invitation.</summary>
    public const string AlreadyHeldMessage = "You help run this gym already.";

    /// <summary>The refusal of inviting to a hidden gym.</summary>
    public const string HiddenGymMessage = "This gym is hidden. Nobody can be invited to it.";

    /// <summary>How long a link works.</summary>
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(7);

    /// <inheritdoc />
    public async Task<GymInvitationCreated> InviteAsync(Guid gymId, GymRole role, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync("Changing who runs a gym", ct);
        await using var held = db;
        var gym = await GymForAsync(db, gymId, user.Id, adminsOnly: true, ct);
        if (gym.IsHidden || !Enum.IsDefined(role))
        {
            throw new UserFacingException(gym.IsHidden ? HiddenGymMessage : "role must be Admin or Moderator.");
        }

        var now = DateTimeOffset.UtcNow;
        await db.GymInvitations.Where(i => i.GymId == gymId && i.ExpiresAt <= now).ExecuteDeleteAsync(ct);
        if (await db.GymInvitations.CountAsync(i => i.GymId == gymId, ct) >= OpenInvitations)
        {
            throw new UserFacingException(InvitationLimitMessage);
        }

        var token = VisitLinkTokens.Create();
        var invitation = new GymInvitation
        {
            GymId = gymId, Role = role, TokenHash = VisitLinkTokens.Hash(token), InvitedById = user.Id, CreatedAt = now, ExpiresAt = now + InvitationLifetime,
        };
        db.GymInvitations.Add(invitation);
        await db.SaveChangesAsync(ct);
        return new GymInvitationCreated(token, invitation.ExpiresAt);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymInvitationView>> InvitationsAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(null, ct);
        await using var held = db;
        await GymForAsync(db, gymId, user.Id, adminsOnly: true, ct);
        var now = DateTimeOffset.UtcNow;
        return await db.GymInvitations.AsNoTracking().Where(i => i.GymId == gymId && i.ExpiresAt > now).OrderBy(i => i.CreatedAt)
            .Select(i => new GymInvitationView(i.Id, i.Role, i.CreatedAt, i.ExpiresAt)).ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task WithdrawInvitationAsync(Guid gymId, Guid invitationId, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync("Changing who runs a gym", ct);
        await using var held = db;
        await GymForAsync(db, gymId, user.Id, adminsOnly: true, ct);
        await db.GymInvitations.Where(i => i.Id == invitationId && i.GymId == gymId).ExecuteDeleteAsync(ct);
    }

    /// <inheritdoc />
    public async Task<GymInvitationOffer?> InvitationAsync(string token, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(null, ct);
        await using var held = db;
        return await WorkingInvitationAsync(db, token, user.Id, ct) is { } found
            ? new GymInvitationOffer(found.GymId, found.Gym.Name, found.Gym.Address, found.Role, found.ExpiresAt, Holds(found.Gym, user.Id, found.Role))
            : null;
    }

    /// <inheritdoc />
    public async Task<Guid> AcceptInvitationAsync(string token, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync("Changing who runs a gym", ct);
        await using var held = db;
        TermsGuard.EnsureAccepted(user, kiosk);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var gymId = (await WorkingInvitationAsync(db, token, user.Id, ct))?.GymId ?? throw new UserFacingException(InvitationGoneMessage);
        await GymRoleLock.TakeAsync(db, [gymId], ct);
        db.ChangeTracker.Clear();
        var invitation = await WorkingInvitationAsync(db, token, user.Id, ct) ?? throw new UserFacingException(InvitationGoneMessage);
        if (Holds(invitation.Gym, user.Id, invitation.Role))
        {
            throw new UserFacingException(AlreadyHeldMessage);
        }

        // The statement that takes the row decides who of two people with the same link gets the role.
        if (await db.GymInvitations.Where(i => i.Id == invitation.Id).ExecuteDeleteAsync(ct) == 0)
        {
            throw new UserFacingException(InvitationGoneMessage);
        }

        db.Entry(invitation).State = EntityState.Detached;
        Grant(db, invitation.Gym, user.Id, invitation.Role);
        await GymBarAccounts.LiftForRoleAsync(db, invitation.Gym.Id, user.Id, user.Id, ct);
        Log(db, invitation.Gym, invitation.InvitedById, GymLogType.MemberSet, user.Id, $"{invitation.Role} by invitation");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Gym {GymId}: {UserId} accepted {Role}, invited by {InviterId}", invitation.GymId, user.Id, invitation.Role, invitation.InvitedById);
        return invitation.GymId;
    }

    private static bool Holds(Gym gym, Guid userId, GymRole role) =>
        gym.Members.FirstOrDefault(m => m.UserId == userId)?.Role is { } own && (own == GymRole.Admin || own == role);

    // The invitation with its gym and roles, tracked; null when the link does not work for this person. It does not for
    // an account on the hidden list, nor when its maker lost the admin role, was suspended or is on a block with the
    // person (either way). All of them read the one answer of a link that is gone.
    private static async Task<GymInvitation?> WorkingInvitationAsync(BlocwerkDbContext db, string token, Guid userId, CancellationToken ct)
    {
        if (!VisitLinkTokens.IsWellFormed(token) || db.IsListedAsHidden(userId))
        {
            return null;
        }

        var (hash, now) = (VisitLinkTokens.Hash(token), DateTimeOffset.UtcNow);
        return await db.GymInvitations.IgnoreQueryFilters().Include(i => i.Gym).ThenInclude(g => g.Members)
            .Where(i => i.TokenHash == hash && i.ExpiresAt > now && !i.Gym.IsHidden
                && i.InvitedBy.DeletedAt == null && i.InvitedBy.SuspendedAt == null
                && (i.InvitedBy.Role == IdentityRole.Admin || i.Gym.Members.Any(m => m.UserId == i.InvitedById && m.Role == GymRole.Admin))
                && !db.UserBlocks.Any(b => (b.BlockerId == userId && b.BlockedId == i.InvitedById) || (b.BlockerId == i.InvitedById && b.BlockedId == userId)))
            .FirstOrDefaultAsync(ct);
    }
}
